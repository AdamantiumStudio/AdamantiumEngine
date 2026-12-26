using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;

namespace Adamantium.Graphics.Core.Assets;

/// <summary>Finds assets through its <see cref="Resolvers"/> and reads them with its <see cref="Readers"/>, both
/// registered before anything is loaded. An asset loaded with <see cref="AssetLoadOptions.AllowDuplication"/> off is
/// cached and read once: loads of it at the same time wait for the one reading, and a load after it was disposed reads
/// it again.</summary>
public class AssetService : DisposableObject, IAssetService
{
    private const string WritingExtension = ".writing";

    // How long a watched file is let settle after its last event: a write comes as a burst of them.
    private const int SettleMilliseconds = 100;

    private static readonly StringComparer FileNameComparer =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly object sync = new();
    private readonly Dictionary<AssetKey, Task<object>> cached = new();
    private readonly Dictionary<string, byte[]> embedded = new(StringComparer.Ordinal);
    // The watched files, by full path, with the cached loads each was read for; a watcher per folder holding any.
    private readonly Dictionary<string, List<AssetKey>> watched = new(FileNameComparer);
    private readonly Dictionary<string, FileSystemWatcher> watchers = new(FileNameComparer);
    private readonly HashSet<string> changedFiles = new(FileNameComparer);
    private Timer settling;

    public AssetService(IDependencyResolver serviceProvider, Satellites satellites)
    {
        ServiceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        Satellites = satellites ?? throw new ArgumentNullException(nameof(satellites));
    }

    public IDependencyResolver ServiceProvider { get; }

    public Satellites Satellites { get; }

    /// <summary>The folder asset names are taken from, unless a load says
    /// <see cref="AssetLoadOptions.IgnoreRootDirectory"/>.</summary>
    public string RootDirectory { get; set; } = string.Empty;

    /// <summary>Where assets are looked for, in turn; the first that finds one wins.</summary>
    public List<IAssetResolver> Resolvers { get; } = new();

    /// <summary>The reader of each type of asset.</summary>
    public Dictionary<Type, IAssetReader> Readers { get; } = new();

    public void Embed(string assetName, byte[] data)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetName);
        ArgumentNullException.ThrowIfNull(data);

        lock (sync)
        {
            embedded[assetName] = data;
        }
    }

    public bool Exists(string assetName)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetName);

        lock (sync)
        {
            if (embedded.ContainsKey(assetName))
            {
                return true;
            }
        }

        return Find(PathOf(assetName, null)) != null;
    }

    public string Resolve(string assetName)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetName);

        return Find(PathOf(assetName, null)) is { } found ? Path.GetFullPath(found) : null;
    }

    public string NameOf(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path))
            return path;

        return Resolvers.OfType<FileSystemAssetResolver>().Select(resolver => resolver.NameOf(path))
            .FirstOrDefault(name => name != null) ?? path;
    }

    public IReadOnlyList<AssetFileInfo> GetAssets(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var files = new DirectoryInfo(folder).EnumerateFiles()
            .Where(file => !file.Name.StartsWith('.') && (file.Attributes & FileAttributes.Hidden) == 0
                           && !file.Name.EndsWith(WritingExtension, StringComparison.OrdinalIgnoreCase))
            .Select(file => file.FullName)
            .ToList();
        var paths = new HashSet<string>(files, FileNameComparer);

        // A model's source is its asset file's, a scene's or a prefab's picture its own: each listed once, as the asset it is of.
        return files
            .Where(file => !paths.Contains(file + AssetFile.FileExtension) && !IsSceneThumbnail(file, paths))
            .Select(file => new AssetFileInfo(file))
            .OrderBy(asset => asset.Name, FileNameComparer)
            .ToList();
    }

    private static bool IsSceneThumbnail(string file, HashSet<string> paths)
    {
        var prefab = Path.ChangeExtension(file, null);
        if (prefab.EndsWith(AssetFileInfo.PrefabExtension, StringComparison.OrdinalIgnoreCase) && paths.Contains(prefab)
            && FileNameComparer.Equals(AssetFileInfo.PrefabThumbnailOf(prefab), file))
            return true;

        var scene = Path.ChangeExtension(file, AssetFileInfo.SceneExtension);
        return paths.Contains(scene) && FileNameComparer.Equals(AssetFileInfo.SceneThumbnailOf(scene), file);
    }

    public T Load<T>(string assetName, object options = null) => (T)Load(typeof(T), assetName, options);

    public async Task<T> LoadAsync<T>(string assetName, object options = null) =>
        (T)await LoadAsync(typeof(T), assetName, options);

    public object Load(Type assetType, string assetName, object options = null)
    {
        return Task.Run(() => LoadAsync(assetType, assetName, options)).GetAwaiter().GetResult();
    }

    public event EventHandler<AssetChangedEventArgs> AssetChanged;

    public void Unload()
    {
        List<Task<object>> loads;
        lock (sync)
        {
            loads = new List<Task<object>>(cached.Values);
            cached.Clear();
            watched.Clear();
            changedFiles.Clear();
            UnwatchEmptyFolders();
        }

        foreach (var load in loads)
        {
            DisposeOnceRead(load);
        }
    }

    public bool Unload<T>(string assetName) => Unload(typeof(T), assetName);

    public bool Unload(Type assetType, string assetName)
    {
        ArgumentNullException.ThrowIfNull(assetType);
        ArgumentNullException.ThrowIfNull(assetName);

        // Every variant of it: as colors and as data alike.
        var loads = new List<Task<object>>();
        lock (sync)
        {
            foreach (var (key, load) in cached)
            {
                if (key.Type == assetType && key.Name == assetName)
                {
                    // A dictionary lets an entry go while it is walked.
                    cached.Remove(key);
                    loads.Add(load);
                }
            }

            Unwatch(assetType, assetName);
        }

        foreach (var load in loads)
        {
            DisposeOnceRead(load);
        }

        return loads.Count > 0;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Unload();
            settling?.Dispose();
        }

        base.Dispose(disposeManagedResources);
    }

    private Task<object> LoadAsync(Type assetType, string assetName, object options)
    {
        ArgumentNullException.ThrowIfNull(assetType);
        ArgumentNullException.ThrowIfNull(assetName);

        if (options is not AssetLoadOptions { AllowDuplication: false } sharedLoad)
        {
            return Task.Run(() => Read(assetType, assetName, options));
        }

        var key = new AssetKey(assetType, assetName, sharedLoad.Variant);
        // The file to watch, found before the lock: resolvers look on disk. An embedded asset has none.
        var file = sharedLoad.WatchesFile && !IsEmbedded(assetName) ? Find(PathOf(assetName, sharedLoad)) : null;
        lock (sync)
        {
            // Watched from now on even when cached already by a load that did not ask to be.
            if (file != null)
            {
                Watch(Path.GetFullPath(file), key);
            }

            if (cached.TryGetValue(key, out var load) && !IsGone(load))
            {
                return load;
            }

            load = Task.Run(() => Read(assetType, assetName, options));
            cached[key] = load;
            return load;
        }
    }

    private bool IsEmbedded(string assetName)
    {
        lock (sync)
        {
            return embedded.ContainsKey(assetName);
        }
    }

    // Under the lock: the file noted as read for the load, its folder watched.
    private void Watch(string file, AssetKey key)
    {
        if (!watched.TryGetValue(file, out var keys))
        {
            watched[file] = keys = new List<AssetKey>();
        }

        if (!keys.Contains(key))
        {
            keys.Add(key);
        }

        var folder = Path.GetDirectoryName(file);
        if (folder == null || watchers.ContainsKey(folder) || !Directory.Exists(folder))
        {
            return;
        }

        var watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
        };
        watcher.Changed += OnFileEvent;
        watcher.Created += OnFileEvent;
        // A file written whole elsewhere and moved over the old one arrives under its own name.
        watcher.Renamed += OnFileEvent;
        watcher.EnableRaisingEvents = true;
        watchers[folder] = watcher;
    }

    // Under the lock: the loads of a name no longer watched.
    private void Unwatch(Type assetType, string assetName)
    {
        List<string> emptied = null;
        foreach (var (file, keys) in watched)
        {
            keys.RemoveAll(key => key.Type == assetType && key.Name == assetName);
            if (keys.Count == 0)
            {
                (emptied ??= new List<string>()).Add(file);
            }
        }

        if (emptied == null)
        {
            return;
        }

        foreach (var file in emptied)
        {
            watched.Remove(file);
        }

        UnwatchEmptyFolders();
    }

    // Under the lock: a folder's watcher let go once no watched file is in it.
    private void UnwatchEmptyFolders()
    {
        List<string> idle = null;
        foreach (var folder in watchers.Keys)
        {
            if (!watched.Keys.Any(file => FileNameComparer.Equals(Path.GetDirectoryName(file), folder)))
            {
                (idle ??= new List<string>()).Add(folder);
            }
        }

        if (idle == null)
        {
            return;
        }

        foreach (var folder in idle)
        {
            watchers.Remove(folder, out var watcher);
            watcher?.Dispose();
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        lock (sync)
        {
            if (!watched.ContainsKey(e.FullPath))
            {
                return;
            }

            changedFiles.Add(e.FullPath);
            settling ??= new Timer(_ => Settle());
            settling.Change(SettleMilliseconds, Timeout.Infinite);
        }
    }

    // The burst over: each changed file's loads let go of and said, outside the lock.
    private void Settle()
    {
        var changed = new List<AssetChangedEventArgs>();
        lock (sync)
        {
            foreach (var file in changedFiles)
            {
                if (!watched.Remove(file, out var keys))
                {
                    continue;
                }

                foreach (var key in keys)
                {
                    cached.Remove(key);
                    changed.Add(new AssetChangedEventArgs(key.Type, key.Name, file));
                }
            }

            changedFiles.Clear();
            UnwatchEmptyFolders();
        }

        foreach (var change in changed)
        {
            AssetChanged?.Invoke(this, change);
        }
    }

    private async Task<object> Read(Type assetType, string assetName, object options)
    {
        if (!Readers.TryGetValue(assetType, out var reader))
        {
            throw new NotSupportedException($"No reader is registered for {assetType.FullName}");
        }

        byte[] data;
        lock (sync)
        {
            embedded.TryGetValue(assetName, out data);
        }

        var path = data != null ? assetName : Find(PathOf(assetName, options as AssetLoadOptions));
        if (path == null)
        {
            throw new AssetNotFoundException($"{assetName} is found by none of the resolvers");
        }

        var parameters = new AssetReaderParameters
        {
            AssetName = assetName,
            AssetPath = path,
            Data = data,
            AssetType = assetType,
            Options = options
        };

        return await reader.ReadAssetAsync(this, parameters).ConfigureAwait(false)
               ?? throw new NotSupportedException($"{reader.GetType().Name} gave nothing for {path}");
    }

    private string PathOf(string assetName, AssetLoadOptions options) =>
        options?.IgnoreRootDirectory == true ? assetName : Path.Combine(RootDirectory ?? string.Empty, assetName);

    private string Find(string assetPath)
    {
        if (Resolvers.Count == 0)
        {
            throw new InvalidOperationException("The asset service has no resolver to look for assets with");
        }

        foreach (var resolver in Resolvers)
        {
            if (resolver.Resolve(assetPath) is { Length: > 0 } found)
            {
                return found;
            }
        }

        return null;
    }

    private static bool IsGone(Task<object> load) =>
        load.IsFaulted || load.IsCanceled || load.IsCompletedSuccessfully && load.Result is DisposableObject { IsDisposed: true };

    private static void DisposeOnceRead(Task<object> load)
    {
        if (load.IsCompletedSuccessfully)
        {
            (load.Result as IDisposable)?.Dispose();
            return;
        }

        load.ContinueWith(read => (read.Result as IDisposable)?.Dispose(), CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    private readonly record struct AssetKey(Type Type, string Name, object Variant);
}
