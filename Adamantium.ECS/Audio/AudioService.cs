using System;
using System.IO;
using Adamantium.Core;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Pulsar;
using Serilog;

namespace Adamantium.ECS.Audio;

/// <summary>The sound of a game, the system: owns the game's <see cref="AudioEngine"/> while a game plays, played to the
/// system's device, with a bus for the game and one for what plays while it is paused; answers the game's code
/// (<see cref="IAudioService"/>); and hosts the main processor (<see cref="MainProcessor"/>), which plays the scene's
/// <see cref="AudioSource"/>s. A paused game pauses its sound, but for the sources that play while it is paused.</summary>
public sealed class AudioService : GameService, IAudioService
{
    /// <summary>How much sound the device keeps ready: enough to ride out a slow frame, little enough to be heard at once.
    /// </summary>
    private static readonly TimeSpan DeviceBuffer = TimeSpan.FromMilliseconds(80);

    private readonly bool _opensDevice;

    private AudioProcessor _mainProcessor = new();
    private AudioEngine _engine;
    private IAudioOutput _output;
    private BusId _gameBus;
    private float _volume = 1f;

    public AudioService(EntityWorld world) : this(world, true)
    {
    }

    /// <summary>A service that plays to no device when <paramref name="opensDevice"/> is false: for tests that render its
    /// <see cref="Engine"/> by hand.</summary>
    internal AudioService(EntityWorld world, bool opensDevice) : base(world)
    {
        _opensDevice = opensDevice;
    }

    /// <summary>The processor that plays the scene's audio sources: an <see cref="AudioProcessor"/>, or one derived from
    /// it in its place; changed only while no game plays. One plays one service's game at a time.</summary>
    public AudioProcessor MainProcessor
    {
        get => _mainProcessor;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_engine != null)
                throw new InvalidOperationException("The main processor is changed only while no game plays.");

            _mainProcessor = value;
        }
    }

    /// <inheritdoc/>
    public AudioEngine Engine => _engine;

    /// <summary>A paused game still has the sources that play while it is paused: they come, go and change.</summary>
    public override bool UpdatesWhilePaused => true;

    /// <inheritdoc/>
    public float Volume
    {
        get => _volume;
        set
        {
            if (!float.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "A volume is finite, and 0 or more.");

            _volume = value;
            _engine?.SetVolume(BusId.Master, value);
        }
    }

    /// <inheritdoc/>
    public void Play(Entity entity) => _mainProcessor.Play(RequireSource(entity));

    /// <inheritdoc/>
    public void Stop(Entity entity) => _mainProcessor.Stop(RequireSource(entity));

    /// <inheritdoc/>
    public bool IsPlaying(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return _mainProcessor.IsPlaying(entity.GetComponent<AudioSource>());
    }

    /// <summary>The frame of the game playing: the main processor follows the scene.</summary>
    public override void Update(AppTime appTime)
    {
        if (_engine != null)
            _mainProcessor.Frame(appTime.FrameTime);

        base.Update(appTime);
    }

    /// <summary>Stops the game's sound too when the service leaves its world while a game plays.</summary>
    public override void UnloadContent()
    {
        EndGame();
        base.UnloadContent();
    }

    protected override void OnStart()
    {
        if (_mainProcessor.PlaysAGame)
            throw new InvalidOperationException("The main processor plays another service's game.");

        _engine = new AudioEngine();
        try
        {
            _gameBus = _engine.AddBus(BusId.Master);
            var pausedBus = _engine.AddBus(BusId.Master);
            _engine.SetVolume(BusId.Master, _volume);
            EntityWorld.Satellites.TryGet<IAssetService>(out var assets);
            if (_opensDevice)
                _output = OpenDevice(_engine);

            _mainProcessor.Start(Scene, _engine, _gameBus, pausedBus, assets);
        }
        catch
        {
            EndGame();
            throw;
        }
    }

    protected override void OnStop() => EndGame();

    protected override void OnPause() => _engine?.SetPaused(_gameBus, true);

    protected override void OnResume() => _engine?.SetPaused(_gameBus, false);

    // The system's device, played from the engine; one that cannot be opened is said in the log and the game plays on
    // unheard, its sound mixed by the clock all the same.
    private static IAudioOutput OpenDevice(AudioEngine engine)
    {
        IAudioOutput output = null;
        try
        {
            output = AudioOutput.CreateDefault(DeviceBuffer);
            output.Start(engine);
            return output;
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException or InvalidOperationException
                                              or IOException or DllNotFoundException or EntryPointNotFoundException
                                              or System.Runtime.InteropServices.ExternalException)
        {
            Log.Logger.Warning(exception, "The game's sound has no device to play to; it plays unheard");
            output?.Dispose();
            output = AudioOutput.CreateSilent(DeviceBuffer);
            output.Start(engine);
            return output;
        }
    }

    private AudioSource RequireSource(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (_engine == null)
            throw new InvalidOperationException("No game plays.");

        return entity.GetComponent<AudioSource>()
               ?? throw new InvalidOperationException($"{entity.Name} has no audio source.");
    }

    private void EndGame()
    {
        try
        {
            _mainProcessor.Stop();
        }
        finally
        {
            try
            {
                _output?.Dispose();
                _engine?.Dispose();
            }
            finally
            {
                _output = null;
                _engine = null;
            }
        }
    }
}
