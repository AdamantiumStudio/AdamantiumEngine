using System.Reflection;
using System.Runtime.Loader;
using Adamantium.ECS;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;

namespace Adamantium.UniverseHost;

/// <summary>Plays a game in an <see cref="IGameUniverse"/>, the same debugged by the editor and on its own: gives the
/// universe the game's content, loads its code by path - the PDB beside it, for a debugger to see -, builds its scene,
/// shows it through the scene's camera and starts the game's services. Made before the universe runs; then
/// <see cref="PrepareAsync"/> once it started, <see cref="Start"/> and <see cref="Stop"/> on its thread.</summary>
public sealed class GamePlayer : IDisposable
{
    private readonly IGameUniverse _universe;
    private readonly GameLaunch _launch;
    private readonly List<string> _codeFolders = [];
    private readonly List<Assembly> _code = [];
    private SceneFile _file;
    private SceneBuilder _builder;
    private IReadOnlyDictionary<string, SceneData> _models;
    private Scene _scene;
    private GameRun _run;

    public GamePlayer(IGameUniverse universe, GameLaunch launch)
    {
        ArgumentNullException.ThrowIfNull(universe);
        ArgumentNullException.ThrowIfNull(launch);
        _universe = universe;
        _launch = launch;
        List<IAssetResolver> folders = [];
        foreach (var folder in launch.ContentFolders)
            folders.Add(new FileSystemAssetResolver(folder));

        _universe.Assets.Resolvers.InsertRange(0, folders);
        foreach (var path in launch.CodeAssemblies)
            _codeFolders.Add(Path.GetDirectoryName(path));

        AssemblyLoadContext.Default.Resolving += ResolveFromCodeFolders;
    }

    /// <summary>Raised for each problem that leaves the game playing without something: a component its code no longer
    /// has, an entity that could not be built.</summary>
    public event EventHandler<string> ProblemFound;

    /// <summary>Reads the scene, loads the game's code and the scene's models, from any thread; the universe draws
    /// meanwhile.</summary>
    public async Task PrepareAsync()
    {
        _file = SceneFile.Read(_launch.ScenePath);
        foreach (var path in _launch.CodeAssemblies)
            _code.Add(AssemblyLoadContext.Default.LoadFromAssemblyPath(path));

        _builder = new SceneBuilder(_universe.EntityWorld.MainScene, _universe.Assets);
        _models = await _builder.LoadModelsAsync(_file);
    }

    /// <summary>Builds the scene prepared and starts the game on it. On the universe's thread, once
    /// <see cref="PrepareAsync"/> is done.</summary>
    public void Start()
    {
        if (_models == null)
            throw new InvalidOperationException("The game is prepared before it starts.");

        var world = _universe.EntityWorld;
        // Before anything of the game reads its settings: each part takes its own section as it starts.
        LaunchSections.Of(world).Set(_launch.Sections);
        foreach (var problem in SceneCode.Replace(world, [], _code))
            ProblemFound?.Invoke(this, "Game code: " + problem);

        // What the libraries of the game's code draw in the scene - controls over its entities - before it is built.
        _universe.AttachSceneRenderingProcessors();
        _builder.Build(_file, _models);
        foreach (var problem in _builder.Problems)
            ProblemFound?.Invoke(this, "Scene: " + problem);

        world.ForceUpdate();
        _scene = world.MainScene;
        if (_scene.FindGameCamera(_universe.IsOwnCamera) is { } camera)
            _universe.LookThrough(camera);
        else if (_launch.View is { } view)
            _universe.LookFrom(view);

        _scene.GameCameraChanged += OnGameCameraChanged;
        _run = GameRun.Start(_scene);
        // Found by its scene: what edits the game outside its frames - the editor where the debugger holds it - tells
        // the game's services of it as the editor does while it plays.
        _scene.Satellites.Add(_run);
    }

    /// <summary>Stops the game's services; nothing when it did not start. On the universe's thread.</summary>
    public void Stop()
    {
        if (_scene != null)
            _scene.GameCameraChanged -= OnGameCameraChanged;

        _run?.Stop();
        _run = null;
        _scene = null;
    }

    public void Dispose() => AssemblyLoadContext.Default.Resolving -= ResolveFromCodeFolders;

    private void OnGameCameraChanged(object sender, EventArgs e)
    {
        if (_scene?.GameCamera is { } marked)
            _universe.LookThrough(marked);
    }

    private Assembly ResolveFromCodeFolders(AssemblyLoadContext context, AssemblyName name)
    {
        foreach (var folder in _codeFolders)
        {
            var path = Path.Combine(folder, name.Name + ".dll");
            if (File.Exists(path))
                return context.LoadFromAssemblyPath(path);
        }

        return null;
    }
}
