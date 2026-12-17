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

/// <summary>The scene's sound while a game plays, attached to its <see cref="AudioService"/>: the scene's
/// <see cref="AudioSource"/>s played as voices of the service's engine and followed as the scene changes, heard from the
/// active <see cref="AudioListener"/>, or the active camera where no listener is on. One derived from it may do more in
/// <see cref="OnStarted"/>, <see cref="OnFrame"/> and <see cref="OnStopped"/>, and say what stands in a source's way
/// (<see cref="OcclusionOf"/>) and where else its sound goes (<see cref="SendsOf"/>).</summary>
public class AudioProcessor : EntityProcessor<AudioService>, IGameProcessor
{
    private const double OcclusionEasingSeconds = 0.2;

    private readonly Dictionary<AudioSource, PlayedSource> _sources = [];
    private readonly Dictionary<string, SoundId> _sounds = new(StringComparer.Ordinal);
    private readonly List<AudioSource> _gone = [];

    private AudioEngine _engine;
    private Scene _scene;
    private IAssetService _assets;
    private BusId _gameBus;
    private BusId _pausedBus;
    private WorldPosition _listenerPosition;
    private IComponent _hearer;
    private Entity _listenerEntity;
    private bool _listenerPlaced;
    private bool _started;
    private long _frame;

    /// <summary>The engine the game's sound is mixed in; null while no game plays.</summary>
    protected AudioEngine Engine => _engine;

    /// <summary>The scene of the game playing; null while none plays.</summary>
    protected Scene Scene => _scene;

    /// <summary>The bus of the game's sound, paused with the game.</summary>
    protected BusId GameBus => _gameBus;

    /// <summary>The bus of what plays while the game is paused.</summary>
    protected BusId PausedBus => _pausedBus;

    /// <summary>Whether it plays a game: from its start to its stop.</summary>
    internal bool PlaysAGame => _engine != null;

    /// <summary>Where the game is heard from this frame: what voices placed in space are placed from.</summary>
    protected WorldPosition ListenerPosition => _listenerPosition;

    protected Entity ListenerEntity => _listenerEntity;

    /// <summary>Plays the sources of <paramref name="scene"/> in its service's engine as a game starts, on the game's bus
    /// or, those that play while the game is paused, on the pause's; sounds read through the world's assets.</summary>
    /// <exception cref="InvalidOperationException">It is attached to no audio service, or that one plays no game.
    /// </exception>
    public void Start(Scene scene)
    {
        var service = AssociatedService ?? throw new InvalidOperationException("The audio processor is attached to "
                                                                               + "no audio service.");
        _engine = service.Engine ?? throw new InvalidOperationException("Its audio service plays no game.");
        try
        {
            _scene = scene;
            _gameBus = service.GameBus;
            _pausedBus = service.PausedBus;
            service.EntityWorld.Satellites.TryGet(out _assets);
            Follow(0);
            OnStarted();
            _started = true;
        }
        catch
        {
            // Not told it stops: it lets the game go now.
            LetGo();
            throw;
        }
    }

    /// <summary>The frame of the game playing - paused too: the listener placed where it hears from, the sources that came
    /// in begun, those that left stopped, and the others brought up to their components.</summary>
    public override void Update(AppTime appTime)
    {
        if (!_started)
            return;

        Follow(appTime.FrameTime);
        OnFrame();
    }

    /// <summary>One processor plays the scene's sources: a second would play each twice.</summary>
    public sealed override bool AllowsMultiple => false;

    /// <summary>Stops the voices it played and forgets the game's sources: the game stopping, before its engine ends, or
    /// the processor detached, its engine playing on without them.</summary>
    public void Stop()
    {
        if (_engine == null)
            return;

        try
        {
            if (_started)
                OnStopped();
        }
        finally
        {
            LetGo();
        }
    }

    // The voices it played stopped where the engine plays on - not where the game ends, its engine silencing them all -,
    // and the game forgotten.
    private void LetGo()
    {
        try
        {
            if (AssociatedService?.State != GameServiceState.Stopping)
            {
                foreach (var played in _sources.Values)
                    StopVoice(played);
            }
        }
        finally
        {
            Forget();
        }
    }

    private void Forget()
    {
        _started = false;
        _engine = null;
        _scene = null;
        _assets = null;
        _sources.Clear();
        _sounds.Clear();
        _listenerPlaced = false;
        _listenerPosition = WorldPosition.Zero;
        _hearer = null;
        _listenerEntity = null;
        _frame = 0;
    }

    /// <summary>Plays <paramref name="source"/> from its beginning: again, where it plays already. One with no sound, or
    /// none that can be read, stays silent.</summary>
    /// <exception cref="InvalidOperationException">The engine has no voice to spare.</exception>
    internal void Play(AudioSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var played = Find(source);
        played.Wanted = true;
        StopVoice(played);
        if (Begin(source, played) && played.Voice == default)
        {
            played.Wanted = false;
            throw new InvalidOperationException(
                $"The engine has no voice to spare for the sound of {source.Owner?.Name}.");
        }
    }

    /// <summary>Stops <paramref name="source"/>, where it plays.</summary>
    internal void Stop(AudioSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!_sources.TryGetValue(source, out var played))
            return;

        played.Wanted = false;
        StopVoice(played);
    }

    /// <summary>Whether <paramref name="source"/> plays: paused with the game, or waiting for its sound to be read, too.
    /// </summary>
    protected internal bool IsPlaying(AudioSource source) =>
        _engine != null && source != null && _sources.TryGetValue(source, out var played) && played.Voice != default
        && _engine.IsPlaying(played.Voice);

    /// <summary>The voice <paramref name="source"/> plays in; none while it does not play.</summary>
    internal VoiceId VoiceOf(AudioSource source) => IsPlaying(source) ? _sources[source].Voice : default;

    /// <summary>The scene's sources begun as the game starts: what a processor derived from this one adds to it - voices
    /// of its own.</summary>
    protected virtual void OnStarted()
    {
    }

    /// <summary>The listener placed and the sources followed, each frame: voices of its own to move.</summary>
    protected virtual void OnFrame()
    {
    }

    /// <summary>The game stopping, its engine still there: what to let go of.</summary>
    protected virtual void OnStopped()
    {
    }

    /// <summary>How much of the way from <paramref name="position"/>, where <paramref name="source"/> is, to the listener is closed: 0 open, as here, to 1 closed. Asked each frame it plays.</summary>
    protected virtual float OcclusionOf(AudioSource source, WorldPosition position) => 0;

    /// <summary>The buses of <see cref="Engine"/> the sound of <paramref name="source"/>, at <paramref name="position"/>, goes to beside its own: none, as here. Asked as it begins to play, and each frame it plays.</summary>
    protected virtual VoiceSends SendsOf(AudioSource source, WorldPosition position) => default;

    private void Follow(double seconds)
    {
        _frame++;
        PlaceListener(seconds);
        foreach (var source in _scene.Components.Of<AudioSource>())
            UpdateSource(source, seconds);

        StopGone();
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

    private void UpdateSource(AudioSource source, double seconds)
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

        if (played.Voice != default && played.Taken != SourceTaking.Of(source))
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
        {
            var most = (float)(Math.Max(0, seconds) / OcclusionEasingSeconds);
            played.Occlusion += Math.Clamp(UsableOcclusionOf(source, position) - played.Occlusion, -most, most);
            _engine.SetPlace(played.Voice, place with { Occlusion = Math.Clamp(played.Occlusion, 0, 1) });
        }

        var sends = SendsOf(source, position);
        if (sends != played.Sends)
        {
            _engine.SetSends(played.Voice, sends);
            played.Sends = sends;
        }

        played.Position = position;
    }

    // Plays a source's sound from its beginning; one with no sound, or none that can be read, stays silent: false.
    private bool Begin(AudioSource source, PlayedSource played)
    {
        played.Taken = SourceTaking.Of(source);
        played.Volume = VolumeOf(source);
        played.Pitch = PitchOf(source);
        if (!TryFindSound(source, out var sound))
            return false;

        SpatialSettings? spatial = source.IsSpatial
            ? new SpatialSettings { Place = FirstPlaceOf(source, played), Attenuation = AttenuationOf(source) }
            : null;
        played.Sends = SendsOf(source, played.Position);
        played.Voice = _engine.Play(sound, new VoiceSettings
        {
            Bus = source.PlaysWhilePaused ? _pausedBus : _gameBus,
            Volume = played.Volume,
            Pitch = played.Pitch,
            Loops = source.Loops,
            Spatial = spatial,
            Sends = played.Sends,
        });
        return true;
    }

    private VoicePlace FirstPlaceOf(AudioSource source, PlayedSource played)
    {
        played.Occlusion = 0;
        if (PlaceOf(played.Position, Vector3F.Zero) is not { } place)
            return default;

        played.Occlusion = UsableOcclusionOf(source, played.Position);
        return place with { Occlusion = played.Occlusion };
    }

    private float UsableOcclusionOf(AudioSource source, WorldPosition position)
    {
        var occlusion = OcclusionOf(source, position);
        return float.IsNaN(occlusion) ? 0 : Math.Clamp(occlusion, 0, 1);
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
        var ears = new Listener();
        IComponent hearer = null;
        Entity entity = null;
        if (FindActiveListener() is { } listener)
        {
            var world = listener.Owner.Transform.GetWorldMatrix();
            position = new WorldPosition(world.TranslationVector);
            var carrier = listener.GetComponent<CameraBase>() ?? listener.GetComponentInParents<CameraBase>();
            ears = carrier != null ? EarsOf(carrier) : EarsOf(world);
            hearer = listener;
            entity = listener.Owner;
        }
        else if (FindActiveCamera() is { } camera)
        {
            position = camera.WorldPosition;
            ears = EarsOf(camera);
            hearer = camera;
            entity = camera.Owner;
        }

        if (!IsAxis(ears.Right) || !IsAxis(ears.Up) || !IsAxis(ears.Forward))
            ears = new Listener();

        // One somewhere not finite hears from where it was last; another taking over has not moved there.
        if (!IsFinite(position.OffsetFrom(WorldPosition.Zero)))
            position = _listenerPosition;

        var velocity = _listenerPlaced && hearer == _hearer
            ? VelocityOf(_listenerPosition, position, seconds)
            : Vector3F.Zero;
        _listenerPosition = position;
        _hearer = hearer;
        _listenerEntity = entity;
        _listenerPlaced = true;
        _engine.SetListener(ears with { Velocity = velocity });
    }

    private static Listener EarsOf(CameraBase camera) => new()
    {
        Right = camera.Right.As<float>(),
        // The view's Y runs down the screen.
        Up = -camera.Up.As<float>(),
        Forward = camera.Forward.As<float>(),
    };

    private static Listener EarsOf(Matrix4x4<double> world) => new()
    {
        // An entity faces -Z, the world's down is +Y: its +X is on its left, as a camera behind it shows.
        Right = -world.Right.As<float>(),
        Up = -world.Up.As<float>(),
        Forward = world.Forward.As<float>(),
    };

    private static bool IsAxis(Vector3F vector) => IsFinite(vector) && vector != Vector3F.Zero;

    // Turning one on turns the others off; of several on all the same - an entity copied with its listener -, the first.
    private AudioListener FindActiveListener()
    {
        foreach (var listener in _scene.Components.Of<AudioListener>())
        {
            if (listener.IsActive)
                return listener;
        }

        return null;
    }

    private CameraBase FindActiveCamera()
    {
        foreach (var camera in _scene.Components.Of<CameraBase>())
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

    /// <summary>How <paramref name="source"/> gets quieter with its distance: its numbers, made usable.</summary>
    protected static Attenuation AttenuationOf(AudioSource source)
    {
        var near = float.IsFinite(source.NearDistance) && source.NearDistance > 0 ? source.NearDistance : 1f;
        var far = float.IsNaN(source.FarDistance) ? near : Math.Max(near, source.FarDistance);
        return new Attenuation { Near = near, Far = far };
    }

    private static float VolumeOf(AudioSource source) =>
        float.IsFinite(source.Volume) ? Math.Max(0, source.Volume) : 1f;

    private static float PitchOf(AudioSource source) =>
        float.IsFinite(source.Pitch) ? Math.Clamp(source.Pitch, 0.01f, 100f) : 1f;
}
