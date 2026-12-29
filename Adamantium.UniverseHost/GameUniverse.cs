using Adamantium.Core.DependencyInjection;
using Adamantium.ECS.Audio;
using Adamantium.ECS.Components;
using Adamantium.ECS.Physics;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Managers;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Events;
using Serilog;

namespace Adamantium.UniverseHost;

/// <summary>The universe a game plays in outside the editor, with the services the editor gives a game: input, physics,
/// transforms and the game's code - none of the editor's own tools - and each output drawn as the game shows it, with the
/// processors the libraries of the game's code bring (<see cref="SceneRenderingProcessorAttribute"/>). An application
/// that gives a game more derives from it and adds that in <see cref="Initialize"/>, after the base's, and has the host
/// make it (<see cref="UniverseHost(Func{IDependencyContainer, IGameUniverse})"/>).</summary>
public class GameUniverse : Universe, IGameUniverse
{
    // The types of scene rendering processor already attached to the output, so each is attached once.
    private readonly HashSet<Type> _attachedProcessorTypes = [];
    private UniverseOutput _output;
    private RenderingService _rendering;
    private Camera _sceneCamera;
    private CameraView _view;

    /// <param name="container">The process's, where the host registered its surfaces and windows.</param>
    /// <param name="graphics">The devices of the application that shows the game, which the game then draws on; null for
    /// devices of its own.</param>
    public GameUniverse(IDependencyContainer container, IGraphicsDeviceService graphics = null)
        : base(graphics == null ? UniverseMode.Standalone : UniverseMode.Slave, graphics?.IsInDebugMode ?? false,
            container, graphics)
    {
        Title = "Game";
        IsFixedTimeStep = true;
        EventAggregator.GetEvent<UniverseOutputCreatedEvent>().Subscribe(OnOutputCreated);
    }

    /// <summary>Shows the game through <paramref name="camera"/>, a camera of its scene, now or once the output comes.
    /// On the universe's thread.</summary>
    public void LookThrough(Camera camera)
    {
        _sceneCamera = camera;
        if (_output != null)
            _output.Camera = camera;
    }

    /// <summary>Shows the game from where the viewer looked, <paramref name="view"/>, through the output's own camera -
    /// for a scene with no camera; now or once the output comes. On the universe's thread.</summary>
    public void LookFrom(CameraView view)
    {
        _view = view;
        if (_output?.OwnCamera is { } own)
            own.ShowFrom(view);
    }

    /// <summary>Whether <paramref name="camera"/> is the output's own, not one of the scene's.</summary>
    public bool IsOwnCamera(Camera camera) => camera != null && camera == _output?.OwnCamera;

    /// <summary>Attaches to the output's rendering the processors the game's code given now names, and the code it
    /// refers to (<see cref="SceneRenderingProcessorAttribute"/>): one of each kind not attached yet. Nothing before the
    /// output comes - it takes them then. On the universe's thread, once the code is given.</summary>
    public void AttachSceneRenderingProcessors()
    {
        if (_rendering == null)
            return;

        foreach (var type in SceneRenderingProcessorAttribute.FindProcessors(Satellites.Get<IWorldCode>().Assemblies))
        {
            if (!_attachedProcessorTypes.Add(type))
                continue;

            try
            {
                _rendering.AttachProcessor((RenderingProcessor)Activator.CreateInstance(type));
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The scene's rendering processor {Processor} could not be made", type.FullName);
            }
        }
    }

    protected override void Initialize()
    {
        base.Initialize();
        Satellites.Add(new Observatory(this, EntityWorld));
        Satellites.Add<IWorldCode>(new WorldCode());
        // The scene's lights, which the rendering takes from it: without them only the ambient light shows anything.
        EntityWorld.MainScene.Satellites.Add(new LightManager(this, EntityWorld.MainScene));
        EntityWorld.CreateService<InputService>(EntityWorld);
        EntityWorld.CreateService<PhysicsService>(EntityWorld).AttachProcessor(new PhysicsProcessor());
        EntityWorld.CreateService<TransformService>(EntityWorld);
        CreateAudioService();
    }

    private void OnOutputCreated(UniverseOutput output)
    {
        _output = output;
        _rendering = CreateRenderService<RenderingService>(output);
        _attachedProcessorTypes.Clear();
        _rendering.AttachProcessor(CreateSceneProcessor());
        AttachSceneRenderingProcessors();
        if (_sceneCamera != null)
            output.Camera = _sceneCamera;
        else if (_view != null && output.OwnCamera is { } own)
            own.ShowFrom(_view);
    }

    /// <summary>The processor that draws the output's scene: a <see cref="ForwardPlusRenderingProcessor"/>. A universe
    /// whose scenes hold more than meshes gives one derived from it that draws that too.</summary>
    protected virtual ForwardPlusRenderingProcessor CreateSceneProcessor() => new();

    /// <summary>Creates the world's audio service with the processors that play the scene's sound; a universe that hears it in a way of its own attaches its own.</summary>
    protected virtual AudioService CreateAudioService()
    {
        var audio = EntityWorld.CreateService<AudioService>(EntityWorld);
        audio.AttachProcessor(new AudioProcessor());
        return audio;
    }
}
