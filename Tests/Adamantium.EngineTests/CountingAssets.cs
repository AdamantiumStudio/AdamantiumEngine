using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics.Core.Assets;

namespace Adamantium.EngineTests;

/// <summary>Assets for tests: those it is given - models, sounds -, each load counted.</summary>
internal sealed class CountingAssets : IAssetService
{
    public Dictionary<string, object> Assets { get; } = new();

    public Dictionary<string, int> Loads { get; } = new();

    public IDependencyResolver ServiceProvider => null;

    public Satellites Satellites { get; } = new();

    public bool Exists(string assetName) => Assets.ContainsKey(assetName);

    /// <summary>Where the assets read from files are.</summary>
    public Dictionary<string, string> Files { get; } = new();

    public string Resolve(string assetName) => Files.GetValueOrDefault(assetName);

    public string NameOf(string path) => path;

    public IReadOnlyList<AssetFileInfo> GetAssets(string folder) => [];

    public void Embed(string assetName, byte[] data)
    {
    }

    public T Load<T>(string assetName, object options = null) =>
        LoadAsync<T>(assetName, options).GetAwaiter().GetResult();

    public Task<T> LoadAsync<T>(string assetName, object options = null)
    {
        Loads[assetName] = Loads.GetValueOrDefault(assetName) + 1;
        return Assets.TryGetValue(assetName, out var asset)
            ? Task.FromResult((T)asset)
            : Task.FromException<T>(new FileNotFoundException(assetName));
    }

    public object Load(Type assetType, string assetName, object options = null) => null;

    public void Unload()
    {
    }

    public bool Unload<T>(string assetName) => false;

    public bool Unload(Type assetType, string assetName) => false;

    // Its assets are made in memory: no file of theirs changes.
    public event EventHandler<AssetChangedEventArgs> AssetChanged
    {
        add { }
        remove { }
    }
}
