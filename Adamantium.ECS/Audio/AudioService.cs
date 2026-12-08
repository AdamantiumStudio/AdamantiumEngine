using System;
using System.Collections.Generic;
using System.IO;
using Adamantium.Core;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Adamantium.Pulsar;
using Serilog;

namespace Adamantium.ECS.Audio;

/// <summary>The sound of a game, the system: while a game plays it mixes the scene's <see cref="AudioSource"/>s in an
/// <see cref="AudioEngine"/> of its own, played to the system's device, heard from the active
/// <see cref="AudioListener"/> - or from the active camera, where no listener is on. A paused game pauses its sound, but
/// for the sources that play while it is paused.</summary>
public sealed class AudioService : GameService, IAudioService
{
    /// <summary>How much sound the device keeps ready: enough to ride out a slow frame, little enough to be heard at once.
    /// </summary>
    private static readonly TimeSpan DeviceBuffer = TimeSpan.FromMilliseconds(80);

    private readonly bool _opensDevice;
    private readonly Dictionary<AudioSource, PlayedSource> _sources = [];
    private readonly Dictionary<string, SoundId> _sounds = new(StringComparer.Ordinal);
    private readonly List<AudioSource> _gone = [];

    private AudioEngine _engine;
    private IAudioOutput _output;
    private IAssetService _assets;
    private BusId _gameBus;
    private BusId _pausedBus;
    private WorldPosition _listenerPosition;
    private object _hearer;
    private bool _listenerPlaced;
    private float _volume = 1f;
    private long _frame;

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
    public void Play(Entity entity)
    {
        var source = RequireSource(entity);
        var played = Find(source);
        played.Wanted = true;
        StopVoice(played);
        if (Begin(source, played) && played.Voice == default)
        {
            played.Wanted = false;
            throw new InvalidOperationException($"The engine has no voice to spare for the sound of {entity.Name}.");
        }
    }

    /// <inheritdoc/>
    public void Stop(Entity entity)
    {
        var source = RequireSource(entity);
        if (!_sources.TryGetValue(source, out var played))
            return;

        played.Wanted = false;
        StopVoice(played);
    }

    /// <inheritdoc/>
    public bool IsPlaying(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return _engine != null && entity.GetComponent<AudioSource>() is { } source
                               && _sources.TryGetValue(source, out var played) && played.Voice != default
                               && _engine.IsPlaying(played.Voice);
    }

    /// <summary>The frame of the game playing: the listener is placed where it hears from, the sources that came in begin,
    /// those that left stop, and the others are brought up to their components.</summary>
    public override void Update(AppTime appTime)
    {
        if (_engine != null)
        {
            _frame++;
            var seconds = appTime.FrameTime;
            PlaceListener(seconds);
            foreach (var source in Each<AudioSource>())
                Keep(source, seconds);

            StopGone();
        }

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
        _engine = new AudioEngine();
        try
        {
            _gameBus = _engine.AddBus(BusId.Master);
            _pausedBus = _engine.AddBus(BusId.Master);
            _engine.SetVolume(BusId.Master, _volume);
            EntityWorld.Satellites.TryGet(out _assets);
            if (_opensDevice)
                _output = OpenDevice(_engine);

            PlaceListener(0);
            foreach (var source in Each<AudioSource>())
                Keep(source, 0);
        }
        catch
        {
            EndGame();
            throw;
        }
    }

    protected override void OnStop() => EndGame();

    protected override void OnPause()
    {
        if (_engine != null)
            _engine.SetPaused(_gameBus, true);
    }

    protected override void OnResume()
    {
        if (_engine != null)
            _engine.SetPaused(_gameBus, false);
    }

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

    private PlayedSource Find(AudioSource source)
    {
        if (!_sources.TryGetValue(source, out var played))
        {
            played = new PlayedSource
            {
                Wanted = source.PlaysOnStart, Position = source.Owner?.Transform.WorldPosition ?? WorldPosition.Zero,
            };
            _sources.Add(source, played);
        }

        played.SeenFrame = _frame;
        return played;
    }

    // Keeps a source of the scene played as its component says: one first seen begins where it plays on start, one whose
    // sound or way of playing changed begins again, one that plays is moved and turned up or down.
    private void Keep(AudioSource source, double seconds)
    {
        var isNew = !_sources.ContainsKey(source);
        var played = Find(source);
        var position = source.Owner.Transform.WorldPosition;
        if (isNew)
        {
            if (played.Wanted)
                Begin(source, played);

            return;
        }

        if (played.Voice != default && !_engine.IsPlaying(played.Voice))
        {
            played.Voice = default;
            played.Wanted = false;
        }

        if (played.Voice != default && played.Taken != Taking.Of(source))
        {
            StopVoice(played);
            played.Wanted = true;
        }

        if (played.Wanted && played.Voice == default)
        {
            played.Position = position;
            Begin(source, played);
            return;
        }

        if (played.Voice == default)
        {
            played.Position = position;
            return;
        }

        var volume = VolumeOf(source);
        if (volume != played.Volume)
        {
            _engine.SetVolume(played.Voice, volume);
            played.Volume = volume;
        }

        var pitch = PitchOf(source);
        if (pitch != played.Pitch)
        {
            _engine.SetPitch(played.Voice, pitch);
            played.Pitch = pitch;
        }

        // One somewhere not finite - flung off by the physics, say - stays heard where it was last.
        if (source.IsSpatial && PlaceOf(position, VelocityOf(played.Position, position, seconds)) is { } place)
            _engine.SetPlace(played.Voice, place);

        played.Position = position;
    }

    // Plays a source's sound from its beginning; one with no sound, or none that can be read, stays silent: false.
    private bool Begin(AudioSource source, PlayedSource played)
    {
        played.Taken = Taking.Of(source);
        played.Volume = VolumeOf(source);
        played.Pitch = PitchOf(source);
        if (!TryFindSound(source, out var sound))
            return false;

        played.Voice = _engine.Play(sound, new VoiceSettings
        {
            Bus = source.PlaysWhilePaused ? _pausedBus : _gameBus,
            Volume = played.Volume,
            Pitch = played.Pitch,
            Loops = source.Loops,
            Spatial = source.IsSpatial
                ? new SpatialSettings
                {
                    Place = PlaceOf(played.Position, Vector3F.Zero) ?? default,
                    Attenuation = AttenuationOf(source),
                }
                : null,
        });
        return true;
    }

    private void StopVoice(PlayedSource played)
    {
        if (played.Voice == default)
            return;

        _engine.Stop(played.Voice);
        played.Voice = default;
    }

    // The sources that left the scene played, or whose entity was disabled, stop and are forgotten: one that comes back
    // is new again.
    private void StopGone()
    {
        foreach (var (source, played) in _sources)
        {
            if (played.SeenFrame != _frame)
                _gone.Add(source);
        }

        foreach (var source in _gone)
        {
            StopVoice(_sources[source]);
            _sources.Remove(source);
        }

        _gone.Clear();
    }

    private bool TryFindSound(AudioSource source, out SoundId sound)
    {
        var path = source.SoundPath;
        sound = default;
        if (string.IsNullOrEmpty(path))
            return false;

        if (_sounds.TryGetValue(path, out sound))
            return sound != default;

        if (_assets == null)
        {
            Log.Logger.Warning("The game has no assets to read the sound {Sound} of {Entity} from; it is silent", path,
                source.Owner?.Name);
        }
        else
        {
            try
            {
                sound = _engine.AddSound(_assets.Load<Sound>(path));
            }
            catch (Exception exception) when (exception is AssetNotFoundException or InvalidDataException or IOException
                                                  or UnauthorizedAccessException or NotSupportedException
                                                  or InvalidOperationException or ArgumentException)
            {
                Log.Logger.Warning(exception, "The sound {Sound} of {Entity} cannot be read; it is silent", path,
                    source.Owner?.Name);
            }
        }

        _sounds[path] = sound;
        return sound != default;
    }

    // Who hears: the entity of the active listener, else the active camera, else one at the world's origin.
    private void PlaceListener(double seconds)
    {
        var position = WorldPosition.Zero;
        var right = Vector3F.UnitX;
        object hearer = null;
        if (FindActiveListener() is { } listener)
        {
            var world = listener.Owner.Transform.GetWorldMatrix();
            position = new WorldPosition(world.TranslationVector);
            right = world.Right.As<float>();
            hearer = listener;
        }
        else if (FindActiveCamera() is { } camera)
        {
            position = camera.WorldPosition;
            right = camera.Right.As<float>();
            hearer = camera;
        }

        if (!IsFinite(right) || right == Vector3F.Zero)
            right = Vector3F.UnitX;

        // One somewhere not finite hears from where it was last; another taking over has not moved there.
        if (!IsFinite(position.OffsetFrom(WorldPosition.Zero)))
            position = _listenerPosition;

        var velocity = _listenerPlaced && hearer == _hearer
            ? VelocityOf(_listenerPosition, position, seconds)
            : Vector3F.Zero;
        _listenerPosition = position;
        _hearer = hearer;
        _listenerPlaced = true;
        _engine.SetListener(new Listener { Right = right, Velocity = velocity });
    }

    // Turning one on turns the others off; of several on all the same - an entity copied with its listener -, the first.
    private AudioListener FindActiveListener()
    {
        foreach (var listener in Each<AudioListener>())
        {
            if (listener.IsActive)
                return listener;
        }

        return null;
    }

    private CameraBase FindActiveCamera()
    {
        foreach (var camera in Each<CameraBase>())
        {
            if (camera.IsActive)
                return camera;
        }

        return null;
    }

    // Where a voice is from the listener; none where that is not finite.
    private VoicePlace? PlaceOf(WorldPosition position, Vector3F velocity)
    {
        var offset = position.OffsetFrom(_listenerPosition);
        return IsFinite(offset) ? new VoicePlace { Position = offset, Velocity = velocity } : null;
    }

    // How fast it went from one place to the next over the frame: none over no time, or where it is not finite.
    private static Vector3F VelocityOf(WorldPosition from, WorldPosition to, double seconds)
    {
        if (seconds <= 0)
            return Vector3F.Zero;

        var velocity = to.OffsetFrom(from) / (float)seconds;
        return IsFinite(velocity) ? velocity : Vector3F.Zero;
    }

    private static bool IsFinite(Vector3F vector) =>
        float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

    private static Attenuation AttenuationOf(AudioSource source)
    {
        var near = float.IsFinite(source.NearDistance) && source.NearDistance > 0 ? source.NearDistance : 1f;
        var far = float.IsNaN(source.FarDistance) ? near : Math.Max(near, source.FarDistance);
        return new Attenuation { Near = near, Far = far };
    }

    private static float VolumeOf(AudioSource source) =>
        float.IsFinite(source.Volume) ? Math.Max(0, source.Volume) : 1f;

    private static float PitchOf(AudioSource source) =>
        float.IsFinite(source.Pitch) ? Math.Clamp(source.Pitch, 0.01f, 100f) : 1f;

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
            _assets = null;
            _sources.Clear();
            _sounds.Clear();
            _listenerPlaced = false;
            _listenerPosition = WorldPosition.Zero;
            _hearer = null;
            _frame = 0;
        }
    }

    /// <summary>What of a source is taken as its voice begins: a change of any of it plays it again.</summary>
    private readonly record struct Taking(string SoundPath, bool Loops, bool IsSpatial, float Near, float Far,
        bool PlaysWhilePaused)
    {
        public static Taking Of(AudioSource source) => new(source.SoundPath, source.Loops, source.IsSpatial,
            source.NearDistance, source.FarDistance, source.PlaysWhilePaused);
    }

    /// <summary>A source of the scene as the service plays it.</summary>
    private sealed class PlayedSource
    {
        /// <summary>Whether it is to play: on start, or as the game's code asked.</summary>
        public bool Wanted;
        public VoiceId Voice;
        public Taking Taken;
        public float Volume;
        public float Pitch;
        public WorldPosition Position;
        public long SeenFrame;
    }
}
