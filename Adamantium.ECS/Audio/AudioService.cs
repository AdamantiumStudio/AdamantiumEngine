using System;
using System.IO;
using Adamantium.ECS.Components;
using Adamantium.Pulsar;
using Serilog;

namespace Adamantium.ECS.Audio;

/// <summary>The sound of a game, the system: owns the game's <see cref="AudioEngine"/> while a game plays, played to the
/// system's device, with a bus for the game and one for what plays while it is paused, and answers the game's code
/// (<see cref="IAudioService"/>). The scene's <see cref="AudioSource"/>s are played by the <see cref="AudioProcessor"/>
/// attached to it; with none, the game is silent. A paused game pauses its sound, but for what plays while it is paused.
/// </summary>
public sealed class AudioService : GameService, IAudioService
{
    /// <summary>How much sound the device keeps ready: enough to ride out a slow frame, little enough to be heard at once.
    /// </summary>
    private static readonly TimeSpan DeviceBuffer = TimeSpan.FromMilliseconds(80);

    private readonly bool _opensDevice;

    private AudioEngine _engine;
    private IAudioOutput _output;
    private BusId _gameBus;
    private BusId _pausedBus;
    private float _volume = 1f;
    private float _mixVolume = 1f;

    public AudioService(EntityWorld world) : this(world, true)
    {
    }

    /// <summary>A service that plays to no device when <paramref name="opensDevice"/> is false: for tests that render its
    /// <see cref="Engine"/> by hand.</summary>
    internal AudioService(EntityWorld world, bool opensDevice) : base(world)
    {
        _opensDevice = opensDevice;
    }

    /// <inheritdoc/>
    public AudioEngine Engine => _engine;

    /// <summary>The bus of the game's sound, paused with the game; the master's while no game plays.</summary>
    public BusId GameBus => _gameBus;

    /// <summary>The bus of what plays while the game is paused - a menu's sounds; the master's while no game plays.
    /// </summary>
    public BusId PausedBus => _pausedBus;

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
            _engine?.SetVolume(BusId.Master, value * _mixVolume);
        }
    }

    public float MixVolume
    {
        get => _mixVolume;
        set
        {
            if (!float.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "A volume is finite, and 0 or more.");

            _mixVolume = value;
            _engine?.SetVolume(BusId.Master, _volume * value);
        }
    }

    /// <inheritdoc/>
    public void Play(Entity entity)
    {
        var source = RequireSource(entity);
        RequireProcessor().Play(source);
    }

    /// <inheritdoc/>
    public void Stop(Entity entity)
    {
        var source = RequireSource(entity);
        RequireProcessor().Stop(source);
    }

    /// <inheritdoc/>
    public bool IsPlaying(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return FindProcessor() is { } processor && processor.IsPlaying(entity.GetComponent<AudioSource>());
    }

    /// <inheritdoc/>
    public VoiceId VoiceOf(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return FindProcessor() is { } processor ? processor.VoiceOf(entity.GetComponent<AudioSource>()) : default;
    }

    /// <summary>Stops the game's sound too when the service leaves its world while a game plays.</summary>
    public override void UnloadContent()
    {
        if (Scene != null)
            Stop();

        base.UnloadContent();
    }

    protected override void OnStart()
    {
        _engine = new AudioEngine();
        try
        {
            _gameBus = _engine.AddBus(BusId.Master);
            _pausedBus = _engine.AddBus(BusId.Master);
            _engine.SetVolume(BusId.Master, _volume * _mixVolume);
            if (_opensDevice)
                _output = OpenDevice(_engine);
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

    // The processor that plays the scene's sources in the game playing: one of its kind is attached at most.
    private AudioProcessor FindProcessor()
    {
        for (var i = 0; i < Processors.Count; i++)
        {
            if (Processors[i] is AudioProcessor { PlaysAGame: true } audio)
                return audio;
        }

        return null;
    }

    private AudioProcessor RequireProcessor() => FindProcessor()
                                                 ?? throw new InvalidOperationException(
                                                     "No audio processor plays the scene's sources.");

    // The processors stopped before - by the game service -, the device and the engine let go.
    private void EndGame()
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
            _gameBus = default;
            _pausedBus = default;
        }
    }
}
