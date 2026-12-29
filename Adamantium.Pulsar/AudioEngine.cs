using Adamantium.Pulsar.Mixing;

namespace Adamantium.Pulsar;

/// <summary>Plays sounds: voices, mixed through a tree of buses. It is heard once an <see cref="IAudioOutput"/> is started
/// with it. What is asked of it, from any thread, is done from the next block it renders on.</summary>
public sealed partial class AudioEngine : IAudioRenderer, IDisposable
{
    private readonly Lock _lock = new();
    private readonly CommandQueue _commands = new();
    private readonly Mixer _mixer;
    private readonly SlotTable _voices;
    private readonly SlotTable _buses;
    private readonly SlotReturns _endedVoices;
    private readonly SlotReturns _removedBuses;
    private readonly int[] _busParents;
    private readonly SoundStreamer _streamer;
    private readonly List<Sound> _sounds = [];
    private readonly List<int> _soundGenerations = [];
    private readonly Stack<int> _freeSounds = [];
    // 1 while the commands are applied or a block is rendered.
    private int _mixing;
    // Of each bus whose frames are recorded, the last before its volume.
    private readonly PlayedFrames[] _busPlayed;
    // Of each bus, the processor last set on it.
    private readonly IBusProcessor[] _busProcessors;
    // Of each bus slot, how many times a processor was set on it: which setting the mixer took off is told by its number.
    private readonly int[] _processorSets;
    // Of each voice slot played at a speed, what stretches its voices: made here, as the mixer allocates none - again
    // only for a sound of more channels. And the channels of each slot's sound.
    private readonly TimeStretch[] _stretches;
    private readonly int[] _voiceChannels;
    // Of each voice slot of a generated sound, what makes its samples: disposed here once the voice is done.
    private readonly ISoundGenerator[] _generators;
    private ISpatializer _spatializer;
    private int _spatializerSet;
    private bool _disposed;

    /// <summary>How many frames are mixed at a time.</summary>
    public const int BlockFrames = 256;

    public AudioEngine()
        : this(new AudioEngineSettings())
    {
    }

    public AudioEngine(AudioEngineSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.Voices, 1, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.AudibleVoices, 1, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.Buses, 1, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfNegative(settings.StreamThreads, nameof(settings));
        if (!(settings.SpeedOfSound > 0 && float.IsFinite(settings.SpeedOfSound)))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.SpeedOfSound, "A speed of sound is more than 0.");
        }

        Settings = settings;
        _voices = new SlotTable(settings.Voices);
        _buses = new SlotTable(settings.Buses);
        _busParents = new int[settings.Buses];
        Array.Fill(_busParents, -1);
        _busPlayed = new PlayedFrames[settings.Buses];
        _busProcessors = new IBusProcessor[settings.Buses];
        _processorSets = new int[settings.Buses];
        _stretches = new TimeStretch[settings.Voices];
        _voiceChannels = new int[settings.Voices];
        _generators = new ISoundGenerator[settings.Voices];
        _endedVoices = new SlotReturns(settings.Voices);
        _removedBuses = new SlotReturns(settings.Buses);
        _streamer = new SoundStreamer(OperatingSystem.IsBrowser() ? 0 : settings.StreamThreads);
        _mixer = new Mixer(settings, _streamer, _endedVoices, _removedBuses);
        // The master, slot 0.
        _buses.TryTake(out _);
    }

    public AudioEngineSettings Settings { get; }

    /// <summary>The frames mixed so far, a block at a time: the time <see cref="VoiceSettings.StartFrame"/> is in.</summary>
    public long Frame => _mixer.Frame;

    /// <summary>How many voices were heard in the last block.</summary>
    public int AudibleVoices => _mixer.Heard;

    /// <summary>How many voices there are, heard or not.</summary>
    public int Voices
    {
        get
        {
            lock (_lock)
            {
                TakeReturns();
                return _voices.Count;
            }
        }
    }

    /// <summary>How many times a streamed voice fell silent: its sound was not read soon enough.</summary>
    public int StreamGaps => _mixer.StreamGaps;

    /// <summary>Why a streamed sound was last cut off; null for none yet.</summary>
    public string StreamProblem => _streamer.Problem;

    /// <summary>Why a bus processor, a generator or a spatializer last threw, and was taken off; null for none yet.</summary>
    public string ProcessorProblem => _mixer.ProcessorProblem;

    public SoundId AddSound(Sound sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        lock (_lock)
        {
            if (!_freeSounds.TryPop(out var slot))
            {
                slot = _sounds.Count;
                _sounds.Add(null);
                _soundGenerations.Add(0);
            }

            _sounds[slot] = sound;
            return new SoundId(slot, ++_soundGenerations[slot]);
        }
    }

    /// <summary>Voices playing it play on.</summary>
    public void RemoveSound(SoundId sound)
    {
        lock (_lock)
        {
            SoundOf(sound);
            _sounds[sound.Slot] = null;
            _freeSounds.Push(sound.Slot);
        }
    }

    public VoiceId Play(SoundId sound) => Play(sound, new VoiceSettings());

    /// <summary>The voice, or none where there are <see cref="AudioEngineSettings.Voices"/> already.</summary>
    public VoiceId Play(SoundId sound, in VoiceSettings settings)
    {
        CheckVolume(settings.Volume);
        CheckPitch(settings.Pitch);
        CheckSpeed(settings.Speed);
        CheckPan(settings.Pan);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.From, TimeSpan.Zero, nameof(settings));
        settings.Spatial?.Check();
        var fade = FramesIn(settings.FadeIn);
        lock (_lock)
        {
            var data = SoundOf(sound);
            var bus = SlotOf(settings.Bus);
            CheckSends(settings.Sends);
            ObjectDisposedException.ThrowIf(_disposed, this);
            TakeReturns();
            var generated = data as GeneratedSound;
            if (generated != null && settings.Speed != 1)
            {
                throw new ArgumentException("A generated sound is not played at another speed.", nameof(settings));
            }

            if (!_voices.TryTake(out var slot))
            {
                return default;
            }

            ISoundGenerator generator = null;
            if (generated != null)
            {
                try
                {
                    generator = generated.Start(this) ?? throw new InvalidOperationException(
                        $"{generated.GetType().Name} started no generator.");
                }
                catch
                {
                    _voices.Free(slot);
                    throw;
                }
            }

            _generators[slot] = generator;
            // One that begins past its end ends at once; a generated one begins where its generator does.
            var from = generated != null ? 0 : (int)Math.Min(data.Frames, data.Format.FramesIn(settings.From));
            var stream = data.IsStreamed ? new SoundStream(data, from, settings.Loops) : null;
            if (stream != null)
            {
                _streamer.Add(stream);
            }

            _mixer.SetPosition(slot, from);
            _voiceChannels[slot] = data.Format.Channels;
            Post(new Command
            {
                Kind = CommandKind.Play,
                Slot = slot,
                Bus = bus,
                Sound = data as SoundData,
                Stream = stream,
                Generated = generated,
                Generator = generator,
                Settings = settings.Spatial is { } spatial
                    ? settings with { Spatial = spatial with { Place = Directed(spatial.Place) } }
                    : settings,
                Frames = fade,
                From = from,
                Stretch = settings.Speed != 1 ? StretchOf(slot) : null,
            });
            return new VoiceId(slot, _voices.GenerationOf(slot));
        }
    }

    public void Stop(VoiceId voice) => Stop(voice, TimeSpan.Zero);

    public void Stop(VoiceId voice, TimeSpan fade) =>
        PostTo(voice, new Command { Kind = CommandKind.Stop, Frames = FramesIn(fade) });

    public void SetPaused(VoiceId voice, bool paused) =>
        PostTo(voice, new Command { Kind = CommandKind.SetVoicePaused, Flag = paused });

    public void SetVolume(VoiceId voice, float volume) => SetVolume(voice, volume, TimeSpan.Zero);

    public void SetVolume(VoiceId voice, float volume, TimeSpan over)
    {
        CheckVolume(volume);
        PostTo(voice, new Command { Kind = CommandKind.SetVoiceVolume, Value = volume, Frames = FramesIn(over) });
    }

    public void SetPitch(VoiceId voice, float pitch)
    {
        CheckPitch(pitch);
        PostTo(voice, new Command { Kind = CommandKind.SetVoicePitch, Value = pitch });
    }

    /// <summary>How fast it plays at its pitch, from 0.25 to 4: its sound laid in pieces, as a player plays faster or
    /// slower. Played so once, it stays so at 1 - its sound as it is, a few milliseconds of it read ahead.</summary>
    public void SetSpeed(VoiceId voice, float speed)
    {
        CheckSpeed(speed);
        lock (_lock)
        {
            TakeReturns();
            if (_voices.Holds(voice.Slot, voice.Generation))
            {
                Post(new Command
                {
                    Kind = CommandKind.SetVoiceSpeed, Slot = voice.Slot, Value = speed, Stretch = StretchOf(voice.Slot),
                });
            }
        }
    }

    public void SetPan(VoiceId voice, float pan)
    {
        CheckPan(pan);
        PostTo(voice, new Command { Kind = CommandKind.SetVoicePan, Value = pan });
    }

    /// <summary>Moves a voice played with <see cref="VoiceSettings.Spatial"/>; one played without is not placed.</summary>
    public void SetPlace(VoiceId voice, in VoicePlace place)
    {
        CheckPlace(place);
        PostTo(voice, new Command { Kind = CommandKind.SetVoicePlace, Place = Directed(place) });
    }

    /// <summary>Has a voice go to the buses of <paramref name="sends"/> beside its own, in place of those it went to: the volume of each changes over a block, and one that names another bus leaves the one before first.</summary>
    /// <exception cref="ArgumentException">A send that is heard names no bus of the engine's.</exception>
    public void SetSends(VoiceId voice, in VoiceSends sends)
    {
        lock (_lock)
        {
            CheckSends(sends);
            PostTo(voice, new Command { Kind = CommandKind.SetVoiceSends, Sends = sends });
        }
    }

    /// <summary>Who hears the voices placed in space; until said, one with +X on the right, still.</summary>
    public void SetListener(in Listener listener)
    {
        if (!IsAxis(listener.Right) || !IsAxis(listener.Up) || !IsAxis(listener.Forward) || !IsFinite(listener.Velocity))
        {
            throw new ArgumentOutOfRangeException(nameof(listener), listener,
                "A listener has a right, an up and a forward, and moves finitely.");
        }

        lock (_lock)
        {
            Post(new Command
            {
                Kind = CommandKind.SetListener,
                Listener = listener with
                {
                    Right = UnitOf(listener.Right), Up = UnitOf(listener.Up), Forward = UnitOf(listener.Forward),
                },
            });
        }
    }

    public ISpatializer Spatializer
    {
        get
        {
            lock (_lock)
            {
                return _mixer.DroppedSpatializerSet == _spatializerSet ? null : _spatializer;
            }
        }
    }

    /// <summary>What makes, from the next block on, what is heard of the voices in space in place of their pan; null for the pan.</summary>
    public void SetSpatializer(ISpatializer spatializer)
    {
        lock (_lock)
        {
            _spatializer = spatializer;
            Post(new Command
            {
                Kind = CommandKind.SetSpatializer, Spatializer = spatializer, SpatializerSet = ++_spatializerSet,
            });
        }
    }

    internal static void CheckPlace(in VoicePlace place)
    {
        if (!IsFinite(place.Position) || !IsFinite(place.Velocity) || !IsFinite(place.Facing))
        {
            throw new ArgumentOutOfRangeException(nameof(place), place, "A place is of finite numbers.");
        }

        if (!(place.Occlusion is >= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(place), place, "An occlusion is from 0 to 1.");
        }
    }

    /// <summary>Its facing of length 1, or none: the mixer divides by no length.</summary>
    internal static VoicePlace Directed(in VoicePlace place) =>
        place.Facing == Vector3F.Zero ? place : place with { Facing = UnitOf(place.Facing) };

    // In double: in float the shortest square to 0, and the longest to infinity.
    private static Vector3F UnitOf(Vector3F vector)
    {
        var length = Math.Sqrt((double)vector.X * vector.X + (double)vector.Y * vector.Y + (double)vector.Z * vector.Z);
        return new Vector3F((float)(vector.X / length), (float)(vector.Y / length), (float)(vector.Z / length));
    }

    /// <summary>Whether it has not ended: paused, unheard and yet to begin are playing too.</summary>
    public bool IsPlaying(VoiceId voice)
    {
        lock (_lock)
        {
            TakeReturns();
            return _voices.Holds(voice.Slot, voice.Generation);
        }
    }

    /// <summary>The generator of a voice of a <see cref="GeneratedSound"/>, as its sound made it; null for a voice that
    /// ended, of a sound that is read, or of a generator of another type.</summary>
    public TGenerator GeneratorOf<TGenerator>(VoiceId voice) where TGenerator : class, ISoundGenerator
    {
        lock (_lock)
        {
            TakeReturns();
            return _voices.Holds(voice.Slot, voice.Generation) ? _generators[voice.Slot] as TGenerator : null;
        }
    }

    /// <summary>Whether a voice of a streamed sound ran dry - its storage was slow - and waits in silence where it got to
    /// for its sound to be read. As of the last block mixed; false for one that ended, and for one yet to begin.
    /// </summary>
    public bool IsBuffering(VoiceId voice)
    {
        lock (_lock)
        {
            TakeReturns();
            return _voices.Holds(voice.Slot, voice.Generation) && _mixer.IsWaiting(voice.Slot);
        }
    }

    /// <summary>The frame of its sound a voice got to; -1 for one that ended.</summary>
    public int PositionOf(VoiceId voice)
    {
        lock (_lock)
        {
            TakeReturns();
            return _voices.Holds(voice.Slot, voice.Generation) ? _mixer.PositionOf(voice.Slot) : -1;
        }
    }

    /// <summary>For tests: the sounds it has.</summary>
    internal int Sounds
    {
        get
        {
            lock (_lock)
            {
                return _sounds.Count - _freeSounds.Count;
            }
        }
    }

    /// <summary>For tests, which render faster than it is heard: no streamed voice wants more now.</summary>
    internal bool IsReadAhead => _streamer.IsIdle;

    /// <exception cref="InvalidOperationException">There are <see cref="AudioEngineSettings.Buses"/> already.</exception>
    public BusId AddBus(BusId parent)
    {
        lock (_lock)
        {
            var parentSlot = SlotOf(parent);
            TakeReturns();
            if (!_buses.TryTake(out var slot))
            {
                throw new InvalidOperationException("There are as many buses as the engine was made for.");
            }

            _busParents[slot] = parentSlot;
            Post(new Command { Kind = CommandKind.AddBus, Slot = slot, Bus = parentSlot, Value = 1 });
            return new BusId(slot, _buses.GenerationOf(slot));
        }
    }

    /// <summary>Removes it and the buses that lead to it, and stops what plays through them.</summary>
    public void RemoveBus(BusId bus)
    {
        lock (_lock)
        {
            var slot = SlotOf(bus);
            if (slot == 0)
            {
                throw new ArgumentException("The master stays.", nameof(bus));
            }

            for (var other = 0; other < _busParents.Length; other++)
            {
                if (LeadsTo(other, slot))
                {
                    _buses.Retire(other);
                    _busPlayed[other] = null;
                    _busProcessors[other] = null;
                }
            }

            Post(new Command { Kind = CommandKind.RemoveBus, Slot = slot });
        }
    }

    public void SetVolume(BusId bus, float volume) => SetVolume(bus, volume, TimeSpan.Zero);

    public void SetVolume(BusId bus, float volume, TimeSpan over)
    {
        CheckVolume(volume);
        PostTo(bus, new Command { Kind = CommandKind.SetBusVolume, Value = volume, Frames = FramesIn(over) });
    }

    public void SetMuted(BusId bus, bool muted) =>
        PostTo(bus, new Command { Kind = CommandKind.SetBusMuted, Flag = muted });

    /// <summary>While any is, only what plays through those that are is heard.</summary>
    public void SetSolo(BusId bus, bool solo) => PostTo(bus, new Command { Kind = CommandKind.SetBusSolo, Flag = solo });

    /// <summary>What plays through it waits, and goes on from there.</summary>
    public void SetPaused(BusId bus, bool paused) =>
        PostTo(bus, new Command { Kind = CommandKind.SetBusPaused, Flag = paused });

    /// <summary>From the next block, <paramref name="processor"/> works on the bus's sound before its volume, in place of
    /// the one set before; null for none. It goes with the bus when the bus is removed. A processor is on one bus at a
    /// time: set on another, it leaves the one it was on - one still fading out as it is removed too. The change is not
    /// faded: what the one replaced still had to make stops there. The output may still be inside it when this returns,
    /// or call it once more.</summary>
    public void SetProcessor(BusId bus, IBusProcessor processor)
    {
        lock (_lock)
        {
            var slot = SlotOf(bus);
            if (processor != null)
            {
                // The mixer takes it off there - off a bus being removed too.
                for (var other = 0; other < _busProcessors.Length; other++)
                {
                    if (_busProcessors[other] == processor)
                    {
                        _busProcessors[other] = null;
                    }
                }
            }

            _busProcessors[slot] = processor;
            Post(new Command
            {
                Kind = CommandKind.SetBusProcessor,
                Slot = slot,
                Processor = processor,
                ProcessorSet = ++_processorSets[slot],
            });
        }
    }

    /// <summary>The processor on the bus, as last set; null for none, for one taken off for throwing, or for a bus that
    /// is gone.</summary>
    public IBusProcessor ProcessorOf(BusId bus)
    {
        lock (_lock)
        {
            TakeReturns();
            return bus == BusId.Master || _buses.Holds(bus.Slot, bus.Generation) ? _busProcessors[bus.Slot] : null;
        }
    }

    /// <summary>How loud the bus goes out after its volume; silence for a bus that is gone, or an engine disposed.</summary>
    public BusLevel LevelOf(BusId bus)
    {
        lock (_lock)
        {
            if (_disposed)
                return default;

            TakeReturns();
            return bus == BusId.Master || _buses.Holds(bus.Slot, bus.Generation)
                ? new BusLevel(_mixer.LevelOf(bus.Slot, 0), _mixer.LevelOf(bus.Slot, 1))
                : default;
        }
    }

    /// <summary>For the output. <paramref name="format"/> is <see cref="AudioFormat.Default"/>.</summary>
    public void Render(Span<float> samples, AudioFormat format)
    {
        if (format != AudioFormat.Default)
        {
            throw new ArgumentException($"The engine mixes in {AudioFormat.Default}, not in {format}.", nameof(format));
        }

        var wait = new SpinWait();
        while (Interlocked.Exchange(ref _mixing, 1) != 0)
        {
            // Another thread applies the commands of a full queue: microseconds.
            wait.SpinOnce(-1);
        }

        try
        {
            ApplyCommands();
            _mixer.Render(samples);
        }
        finally
        {
            Volatile.Write(ref _mixing, 0);
        }
    }

    /// <summary>Of a bus whose frames are recorded (<see cref="RecordPlayed"/>), the last mixed into it, before its volume and
    /// its mute, as many as <paramref name="frames"/> holds (stereo, side by side), up to <see cref="PlayedCapacity"/>;
    /// how many there were. For what shows the sound - a spectrum, a level meter. None of a bus that keeps none, is
    /// gone, or is no bus of this engine's.</summary>
    internal int CopyPlayed(BusId bus, Span<float> frames)
    {
        lock (_lock)
        {
            TakeReturns();
            return _buses.Holds(bus.Slot, bus.Generation) && _busPlayed[bus.Slot] is { } played ? played.CopyTo(frames) : 0;
        }
    }

    /// <summary>From now on, the frames mixed into <paramref name="bus"/> are stored before its volume, and what plays
    /// through it is mixed however quiet it is heard - silent, but there to be shown; ranked by how loud it is heard,
    /// it gives its place up first.</summary>
    internal void RecordPlayed(BusId bus)
    {
        lock (_lock)
        {
            var slot = SlotOf(bus);
            if (slot == 0 || _busPlayed[slot] != null)
            {
                return;
            }

            _busPlayed[slot] = new PlayedFrames();
            Post(new Command { Kind = CommandKind.KeepBusPlayed, Slot = slot, Played = _busPlayed[slot] });
        }
    }

    /// <summary>The most frames <see cref="CopyPlayed"/> gives: 85 ms.</summary>
    internal const int PlayedCapacity = PlayedFrames.Capacity;

    /// <summary>Stops reading streamed sounds and ends generated ones. An output that still plays it plays out what
    /// there is.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            // Between two blocks: the voices of generated sounds go - those still waiting in the queue too - before
            // their generators are disposed, so none is asked for a block after.
            var wait = new SpinWait();
            while (Interlocked.Exchange(ref _mixing, 1) != 0)
            {
                wait.SpinOnce(-1);
            }

            try
            {
                ApplyCommands();
                _mixer.ForgetGenerated();
            }
            finally
            {
                Volatile.Write(ref _mixing, 0);
            }

            for (var slot = 0; slot < _generators.Length; slot++)
            {
                ReleaseGenerator(slot);
            }
        }

        StopRecordings();
        _streamer.Dispose();
    }

    // Under the lock, the mixer done with the slot. A generator that throws is not the engine's to answer for.
    private void ReleaseGenerator(int slot)
    {
        var generator = _generators[slot];
        _generators[slot] = null;
        try
        {
            generator?.Dispose();
        }
        catch (Exception)
        {
        }
    }

    private static long FramesIn(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        return AudioFormat.Default.FramesIn(duration);
    }

    private static void CheckVolume(float volume)
    {
        if (!(volume >= 0 && float.IsFinite(volume)))
        {
            throw new ArgumentOutOfRangeException(nameof(volume), volume, "A volume is 0 or more.");
        }
    }

    private static void CheckPitch(float pitch)
    {
        if (pitch is not (>= 0.01f and <= 100))
        {
            throw new ArgumentOutOfRangeException(nameof(pitch), pitch, "A pitch is from 0.01 to 100.");
        }
    }

    internal static void CheckSpeed(float speed)
    {
        if (speed is not (>= TimeStretch.LeastSpeed and <= TimeStretch.MostSpeed))
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "A speed is from 0.25 to 4.");
        }
    }

    // Under the lock: of as many channels as the slot's sound.
    private TimeStretch StretchOf(int slot) =>
        _stretches[slot] is { } stretch && stretch.Channels >= _voiceChannels[slot]
            ? stretch
            : _stretches[slot] = new TimeStretch(_voiceChannels[slot]);

    private static bool IsFinite(Vector3F vector) =>
        float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

    private static bool IsAxis(Vector3F vector) => IsFinite(vector) && vector != Vector3F.Zero;

    private static void CheckPan(float pan)
    {
        if (pan is not (>= -1 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(pan), pan, "A pan is from -1 to 1.");
        }
    }

    private Sound SoundOf(SoundId sound)
    {
        if ((uint)sound.Slot < (uint)_sounds.Count && _soundGenerations[sound.Slot] == sound.Generation &&
            _sounds[sound.Slot] is { } data)
        {
            return data;
        }

        throw new ArgumentException("The engine has no such sound.", nameof(sound));
    }

    private int SlotOf(BusId bus)
    {
        if (bus == BusId.Master || _buses.Holds(bus.Slot, bus.Generation))
        {
            return bus.Slot;
        }

        throw new ArgumentException("The engine has no such bus.", nameof(bus));
    }

    private void CheckSends(in VoiceSends sends)
    {
        CheckSend(sends.First);
        CheckSend(sends.Second);
    }

    private void CheckSend(in VoiceSend send)
    {
        CheckVolume(send.Volume);
        if (send.Volume > 0)
        {
            SlotOf(send.Bus);
        }
    }

    private bool LeadsTo(int bus, int other)
    {
        while (bus >= 0 && bus != other)
        {
            bus = _busParents[bus];
        }

        return bus == other;
    }

    private void PostTo(VoiceId voice, Command command)
    {
        lock (_lock)
        {
            TakeReturns();
            if (_voices.Holds(voice.Slot, voice.Generation))
            {
                command.Slot = voice.Slot;
                Post(command);
            }
        }
    }

    private void PostTo(BusId bus, Command command)
    {
        lock (_lock)
        {
            command.Slot = SlotOf(bus);
            Post(command);
        }
    }

    private void TakeReturns()
    {
        while (_endedVoices.TryTake(out var voice))
        {
            ReleaseGenerator(voice);
            _voices.Free(voice);
        }

        while (_removedBuses.TryTake(out var bus))
        {
            _busParents[bus] = -1;
            _buses.Free(bus);
        }

        // Unless one was set on the bus since - the same one again too.
        while (_mixer.TryTakeDropped(out var bus, out var set))
        {
            if (_processorSets[bus] == set)
            {
                _busProcessors[bus] = null;
            }
        }
    }

    // A full queue means no output takes from it, or not now: its commands are applied here.
    private void Post(in Command command)
    {
        while (!_commands.TryAdd(command))
        {
            if (Interlocked.Exchange(ref _mixing, 1) == 0)
            {
                try
                {
                    ApplyCommands();
                }
                finally
                {
                    Volatile.Write(ref _mixing, 0);
                }
            }
            else
            {
                Thread.Yield();
            }
        }
    }

    private void ApplyCommands()
    {
        while (_commands.TryTake(out var command))
        {
            _mixer.Apply(command);
        }
    }
}
