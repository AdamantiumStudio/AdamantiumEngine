using System.Numerics;
using System.Runtime.InteropServices;

namespace Adamantium.Pulsar.Mixing;

/// <summary>Voices and buses, as the output's thread has them: changed by commands alone. Allocates nothing once made.
/// </summary>
internal sealed class Mixer
{
    // 5 ms: how finely a gain moves, and how fast one with no time of its own does.
    private const int BlockFrames = AudioEngine.BlockFrames;
    // The rank of a voice mixed only to be shown: below every one heard, whatever its priority.
    private const long NotHeard = long.MinValue;
    private const int Channels = 2;
    private const int SendsAVoice = 2;
    // -80 dB.
    private const float LeastHeard = 0.0001f;
    // A voice heard already is preferred to one as loud.
    private const float KeepHeard = 1.25f;
    // 50 ms: how fast a Doppler shift follows a place, not stepping a block at a time.
    private const int DopplerFrames = 2400;
    private const float DegreesPerRadian = 180 / MathF.PI;
    private static readonly float LevelFall = MathF.Pow(10, -60f / 20 * BlockFrames / AudioFormat.Default.SampleRate);

    private readonly int _sampleRate = AudioFormat.Default.SampleRate;
    private readonly float _speedOfSound;
    private Listener _listener = new();
    private readonly Voice[] _voices;
    private readonly VoiceSpace[] _spaces;
    private readonly BusSend[] _sends;
    private readonly Bus[] _buses;
    private readonly int[] _active;
    private readonly HighestRanked _loudest;
    private readonly SoundStreamer _streamer;
    private readonly int[] _positions;
    private readonly bool[] _waiting;
    // Parents before their children.
    private readonly int[] _busOrder;
    private readonly float[] _levels;
    private readonly float[] _read = new float[BlockFrames * AudioFormat.MostChannels];
    private readonly float[] _mixed = new float[BlockFrames * Channels];
    private int _mixedTaken = BlockFrames * Channels;
    private readonly float[] _placed = new float[BlockFrames];
    private readonly float[] _placedOutput = new float[BlockFrames * Channels];
    private ISpatializer _spatializer;
    private int _spatializerSet;
    private int _droppedSpatializerSet;
    private readonly SlotReturns _endedVoices;
    private readonly SlotReturns _removedBuses;
    // Of each bus slot, the setting of the processor last taken off for throwing, until the game takes it; 0 for none.
    private readonly int[] _droppedSets;
    private readonly SlotReturns _droppedSlots;
    private int _activeCount;
    private int _busCount;
    private int _heard;
    private long _frame;
    private int _streamGaps;
    private string _processorProblem;

    public Mixer(AudioEngineSettings settings, SoundStreamer streamer, SlotReturns endedVoices, SlotReturns removedBuses)
    {
        _streamer = streamer;
        _speedOfSound = settings.SpeedOfSound;
        _voices = new Voice[settings.Voices];
        _spaces = new VoiceSpace[settings.Voices];
        _sends = new BusSend[settings.Voices * SendsAVoice];
        _active = new int[settings.Voices];
        _loudest = new HighestRanked(Math.Min(settings.AudibleVoices, settings.Voices));
        _positions = new int[settings.Voices];
        _waiting = new bool[settings.Voices];
        _buses = new Bus[settings.Buses];
        _busOrder = new int[settings.Buses];
        _levels = new float[settings.Buses * Channels];
        _endedVoices = endedVoices;
        _removedBuses = removedBuses;
        _droppedSets = new int[settings.Buses];
        _droppedSlots = new SlotReturns(settings.Buses);
        foreach (ref var bus in _buses.AsSpan())
        {
            bus.Samples = new float[BlockFrames * Channels];
        }

        AddBus(0, -1);
    }

    public long Frame => Volatile.Read(ref _frame);

    public int Heard => Volatile.Read(ref _heard);

    public int StreamGaps => Volatile.Read(ref _streamGaps);

    public string ProcessorProblem => Volatile.Read(ref _processorProblem);

    public int DroppedSpatializerSet => Volatile.Read(ref _droppedSpatializerSet);

    /// <summary>A bus channel's loudest sample after its volume, falling 60 dB a second.</summary>
    public float LevelOf(int bus, int channel) => Volatile.Read(ref _levels[bus * Channels + channel]);

    /// <summary>The frame of its sound a voice got to.</summary>
    public int PositionOf(int voice) => Volatile.Read(ref _positions[voice]);

    /// <summary>A streamed voice ran dry, and waits in silence for its sound to be read.</summary>
    public bool IsWaiting(int voice) => Volatile.Read(ref _waiting[voice]);

    /// <summary>For one about to be played: the mixer is done with its slot.</summary>
    public void SetPosition(int voice, int frame)
    {
        Volatile.Write(ref _positions[voice], frame);
        Volatile.Write(ref _waiting[voice], false);
    }

    public void Apply(in Command command)
    {
        switch (command.Kind)
        {
            case CommandKind.Play:
                Play(command);
                break;
            case CommandKind.Stop:
                Stop(ref _voices[command.Slot], Math.Max(1, command.Frames));
                break;
            case CommandKind.SetVoicePaused:
                _voices[command.Slot].Paused = command.Flag;
                break;
            case CommandKind.SetVoiceVolume:
                _voices[command.Slot].Volume.Set(command.Value, command.Frames);
                break;
            case CommandKind.SetVoicePitch:
                _voices[command.Slot].Pitch = command.Value;
                break;
            case CommandKind.SetVoiceSpeed:
                SetSpeed(ref _voices[command.Slot], command.Stretch, command.Value);
                break;
            case CommandKind.SetVoicePan:
                _voices[command.Slot].Pan = command.Value;
                break;
            case CommandKind.SetVoicePlace:
                _spaces[command.Slot].Place = command.Place;
                break;
            case CommandKind.SetVoiceSends:
                SetSends(command.Slot, command.Sends);
                break;
            case CommandKind.SetListener:
                _listener = command.Listener;
                break;
            case CommandKind.AddBus:
                AddBus(command.Slot, command.Bus);
                break;
            case CommandKind.RemoveBus:
                _buses[command.Slot].Removing = true;
                break;
            case CommandKind.SetBusVolume:
                _buses[command.Slot].Volume.Set(command.Value, command.Frames);
                break;
            case CommandKind.SetBusMuted:
                _buses[command.Slot].Muted = command.Flag;
                break;
            case CommandKind.SetBusSolo:
                _buses[command.Slot].Solo = command.Flag;
                break;
            case CommandKind.SetBusPaused:
                _buses[command.Slot].Paused = command.Flag;
                break;
            case CommandKind.KeepBusPlayed:
                _buses[command.Slot].Played = command.Played;
                break;
            case CommandKind.RecordBus:
                _buses[command.Slot].Recorded = command.Recorded;
                break;
            case CommandKind.SetBusProcessor:
                // On one bus at a time: it leaves the one it was on, one still fading out as it is removed too.
                for (var index = 0; index < _busCount && command.Processor != null; index++)
                {
                    if (_buses[_busOrder[index]].Processor == command.Processor)
                    {
                        _buses[_busOrder[index]].Processor = null;
                    }
                }

                _buses[command.Slot].Processor = command.Processor;
                _buses[command.Slot].ProcessorSet = command.ProcessorSet;
                break;
            case CommandKind.SetSpatializer:
                SetSpatializer(command.Spatializer, command.SpatializerSet);
                break;
        }
    }

    /// <summary>Whole blocks are mixed, however little is asked for: a gain takes a block to move.</summary>
    public void Render(Span<float> samples)
    {
        while (samples.Length != 0)
        {
            if (_mixedTaken == _mixed.Length)
            {
                MixBlock();
                _mixedTaken = 0;
            }

            var taken = Math.Min(samples.Length, _mixed.Length - _mixedTaken);
            _mixed.AsSpan(_mixedTaken, taken).CopyTo(samples);
            _mixedTaken += taken;
            samples = samples[taken..];
        }
    }

    private void MixBlock()
    {
        ReadBuses();
        SelectHeard();
        var streamsWantMore = false;
        for (var index = 0; index < _activeCount; index++)
        {
            var slot = _active[index];
            ref var voice = ref _voices[slot];
            MixVoice(ref voice, slot);
            Volatile.Write(ref _positions[slot], PositionOf(voice));
            Volatile.Write(ref _waiting[slot], IsWaiting(voice));
            streamsWantMore |= voice.Stream is { WantsMore: true };
        }

        if (streamsWantMore)
        {
            _streamer.Wake();
        }

        MixBuses();
        ForgetEnded();
        ForgetRemoved();
        Volatile.Write(ref _frame, _frame + BlockFrames);
    }

    // The frame of its sound heard: where it is read to, less what its stretch read ahead - back round its loop, where
    // the reading went round it.
    private int PositionOf(in Voice voice)
    {
        var read = voice.Stream?.SoundFrame ?? (int)(voice.Position >> 32);
        if (voice.Stretch == null)
        {
            return read;
        }

        var heard = read - (int)(voice.Stretch.Behind * SoundReader.StepOf(voice, _sampleRate) >> 32);
        var loop = voice.Stream?.Loop ?? voice.Sound.Loop;
        var hasLooped = voice.Stream?.HasLooped ?? voice.HasLooped;
        if (hasLooped && heard < loop.Start)
        {
            heard = loop.End - (loop.Start - heard) % (loop.End - loop.Start);
        }

        return Math.Max(0, heard);
    }

    // Ran dry. Not one yet to begin: every play and seek waits a moment for its first part.
    private static bool IsWaiting(in Voice voice) => voice.Starved && !voice.Ended;

    private void SetStarved(ref Voice voice, bool starved)
    {
        _streamGaps += starved && !voice.Starved ? 1 : 0;
        voice.Starved = starved;
    }

    // Played at a speed for the first time, its stretch begins where it is; one told of 1 plays on as it does.
    private static void SetSpeed(ref Voice voice, TimeStretch stretch, float speed)
    {
        // A generated one sounds as its generator makes it.
        if (voice.Generator != null)
        {
            return;
        }

        if (voice.Stretch == null)
        {
            if (speed == 1)
            {
                return;
            }

            voice.Stretch = stretch;
            stretch.Reset(voice.Format.Channels);
        }

        voice.Stretch.Speed = speed;
    }

    // Stopped again, it ends as soon as either says.
    private static void Stop(ref Voice voice, long frames)
    {
        if (!voice.Stopping || frames < voice.Fade.Left)
        {
            voice.Stopping = true;
            voice.Fade.Set(0, frames);
        }
    }

    private void Play(in Command command)
    {
        var settings = command.Settings;
        ref var voice = ref _voices[command.Slot];
        voice = new Voice
        {
            Sound = command.Sound,
            Stream = command.Stream,
            Generated = command.Generated,
            Generator = command.Generator,
            Bus = command.Bus,
            Priority = settings.Priority,
            Loops = settings.Loops,
            Pitch = settings.Pitch,
            Pan = settings.Pan,
            Volume = new Ramp(settings.Volume),
            Fade = new Ramp(0),
            StartFrame = Math.Max(0, settings.StartFrame),
            // A stream begins there itself.
            Position = command.Stream == null ? (long)command.From << 32 : 0,
            IsSpatial = settings.Spatial.HasValue,
        };
        if (command.Stretch != null)
        {
            SetSpeed(ref voice, command.Stretch, settings.Speed);
        }

        _spaces[command.Slot] = new VoiceSpace
        {
            Settings = settings.Spatial ?? default,
            Place = settings.Spatial?.Place ?? default,
        };
        // Its first block at its place's pitch.
        voice.Doppler = new Ramp(voice.IsSpatial ? Locate(ref voice, ref _spaces[command.Slot]) : 1);
        voice.Fade.Set(1, command.Frames);
        SendsOf(command.Slot).Clear();
        SetSends(command.Slot, settings.Sends);
        _active[_activeCount++] = command.Slot;
    }

    private Span<BusSend> SendsOf(int voice) => _sends.AsSpan(voice * SendsAVoice, SendsAVoice);

    private void SetSends(int voice, in VoiceSends sends)
    {
        var present = SendsOf(voice);
        SetSend(ref present[0], sends.First);
        SetSend(ref present[1], sends.Second);
    }

    private static void SetSend(ref BusSend send, in VoiceSend to)
    {
        send.Volume = to.Volume;
        if (to.Volume > 0)
        {
            send.NextBus = to.Bus.Slot;
        }

        if (send.Gain == 0)
        {
            send.Bus = send.NextBus;
        }
    }

    private static float GainOf(in Voice voice, in BusSend send) =>
        voice.Selected && send.Bus == send.NextBus ? voice.Volume.Value * voice.Fade.Value * send.Volume : 0;

    private void BeginSends(in Voice voice, int slot)
    {
        foreach (ref var send in SendsOf(slot))
        {
            send.Gain = GainOf(voice, send);
        }
    }

    private bool IsSending(in Voice voice, int slot)
    {
        foreach (ref readonly var send in SendsOf(slot))
        {
            if (send.Gain != 0 || GainOf(voice, send) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private float SentLoudness(int voice)
    {
        var loudest = 0f;
        foreach (ref readonly var send in SendsOf(voice))
        {
            if (send.Volume > 0)
            {
                loudest = Math.Max(loudest, send.Volume * _buses[send.NextBus].Loudness);
            }
        }

        return loudest;
    }

    private void AddSends(in Voice voice, int slot, ReadOnlySpan<float> read, int got, int offset, int channels)
    {
        var frames = read.Length / channels;
        foreach (ref var send in SendsOf(slot))
        {
            var gain = GainOf(voice, send);
            if (gain != 0 || send.Gain != 0)
            {
                ref var bus = ref _buses[send.Bus];
                PrepareBus(ref bus);
                var step = (gain - send.Gain) / frames;
                AddRamped(read, bus.Samples.AsSpan(offset * Channels, got * Channels), channels, send.Gain, send.Gain, step, step);
                send.Gain = gain;
            }

            if (gain == 0)
            {
                send.Bus = send.NextBus;
            }
        }
    }

    private void AddBus(int slot, int parent)
    {
        _buses[slot] = new Bus { Parent = parent, Volume = new Ramp(1), Samples = _buses[slot].Samples };
        _busOrder[_busCount++] = slot;
        Volatile.Write(ref _levels[slot * Channels], 0);
        Volatile.Write(ref _levels[slot * Channels + 1], 0);
    }

    private void ReadBuses()
    {
        var anySolo = false;
        for (var index = 0; index < _busCount; index++)
        {
            anySolo |= _buses[_busOrder[index]].Solo;
        }

        for (var index = 0; index < _busCount; index++)
        {
            ref var bus = ref _buses[_busOrder[index]];
            bus.Loudness = bus.Volume.Highest;
            bus.IsPaused = bus.Paused;
            bus.IsSolo = bus.Solo || !anySolo;
            bus.KeepsFrames = bus.Played != null;
            if (bus.Parent >= 0)
            {
                ref var parent = ref _buses[bus.Parent];
                bus.Loudness *= parent.Loudness;
                bus.IsPaused |= parent.IsPaused;
                bus.IsSolo |= parent.IsSolo;
                bus.KeepsFrames |= parent.KeepsFrames;
                bus.Removing |= parent.Removing;
            }

            if (bus.Muted || bus.Removing)
            {
                bus.Loudness = 0;
            }

            bus.IsHeard = bus.IsSolo;
            bus.Volume.Advance(BlockFrames);
        }

        // Children after their parents: from the last up.
        for (var index = _busCount - 1; index >= 0; index--)
        {
            ref var bus = ref _buses[_busOrder[index]];
            if (bus.IsHeard && bus.Parent >= 0)
            {
                _buses[bus.Parent].IsHeard = true;
            }
        }
    }

    private void SelectHeard()
    {
        _loudest.Clear();
        for (var index = 0; index < _activeCount; index++)
        {
            ref var voice = ref _voices[_active[index]];
            ref var bus = ref _buses[voice.Bus];
            if (voice.IsSpatial)
            {
                var doppler = Locate(ref voice, ref _spaces[_active[index]]);
                if (doppler != voice.Doppler.Target)
                {
                    voice.Doppler.Set(doppler, DopplerFrames);
                }
            }

            var loudness = voice.Volume.Highest * voice.Fade.Highest * (voice.Selected ? KeepHeard : 1) *
                Math.Max(bus.Loudness * (voice.IsSpatial ? voice.SpaceGain : 1), SentLoudness(_active[index]));
            voice.IsReady = voice.Stream == null || voice.Stream.IsReady;
            // Of a bus whose frames are stored, mixed however quiet, to be shown; ranked by how loud it is heard, so a
            // silent one is the first to give its place up.
            voice.Selected = (loudness > LeastHeard || bus.KeepsFrames && !bus.Removing) && bus.IsSolo &&
                !voice.Paused && !bus.IsPaused && !voice.IsRingingOut &&
                (voice.Started || (voice.StartFrame < _frame + BlockFrames && voice.IsReady));
            if (voice.Selected)
            {
                // A positive float's bits are in its order, and more than 0: one heard ranks above NotHeard.
                var rank = loudness > LeastHeard
                    ? ((long)voice.Priority << 32) + BitConverter.SingleToInt32Bits(loudness)
                    : NotHeard;
                var dropped = _loudest.Add(rank, _active[index]);
                if (dropped >= 0)
                {
                    _voices[dropped].Selected = false;
                }
            }
        }

        // Those mixed only to be shown are not heard.
        Volatile.Write(ref _heard, _loudest.CountAbove(NotHeard));
    }

    private void MixVoice(ref Voice voice, int slot)
    {
        var frames = BlockFrames;
        ref var bus = ref _buses[voice.Bus];
        if (voice.IsRingingOut)
        {
            RingOut(ref voice, slot, ref bus);
            voice.Ended = true;
            return;
        }

        var paused = voice.Paused || bus.IsPaused;
        var offset = 0;
        if (!voice.Started)
        {
            if (voice.Stopping)
            {
                voice.Ended = true;
                return;
            }

            if (paused || voice.StartFrame >= _frame + frames || !voice.IsReady)
            {
                return;
            }

            offset = (int)Math.Max(0, voice.StartFrame - _frame);
            frames -= offset;
            voice.Started = true;
            // Its first sample is heard as it is.
            SetGains(ref voice);
            BeginSends(voice, slot);
        }

        if (paused && voice.Left == 0 && voice.Right == 0 && !IsSending(voice, slot))
        {
            RingOut(ref voice, slot, ref bus);
            voice.Ended = voice.Stopping;
            return;
        }

        voice.Volume.Advance(frames);
        voice.Fade.Advance(frames);
        if (voice.IsSpatial)
        {
            voice.Doppler.Advance(frames);
        }
        var left = voice.Left;
        var right = voice.Right;
        SetGains(ref voice);
        if (voice.Generator != null)
        {
            MixGenerated(ref voice, slot, ref bus, offset, frames, left, right);
            return;
        }

        bool goesOn;
        var step = SoundReader.StepOf(voice, _sampleRate);
        if (left == 0 && right == 0 && voice.Left == 0 && voice.Right == 0 && !IsSending(voice, slot))
        {
            RingOut(ref voice, slot, ref bus);
            var starved = false;
            goesOn = voice.Stretch != null ? voice.Stretch.Skip(ref voice, step, frames, out starved)
                : voice.Stream == null ? SoundReader.Skip(ref voice, step, frames)
                : StreamReader.Skip(ref voice, step, frames, out starved);
            SetStarved(ref voice, starved);
        }
        else
        {
            var channels = voice.Format.Channels;
            var read = _read.AsSpan(0, frames * channels);
            int got;
            if (voice.Stream == null && voice.Stretch == null)
            {
                got = SoundReader.Read(ref voice, step, read);
            }
            else
            {
                var starved = false;
                got = voice.Stretch != null
                    ? voice.Stretch.Read(ref voice, step, read, out starved)
                    : StreamReader.Read(ref voice, step, read, out starved);
                SetStarved(ref voice, starved);
            }

            AddVoice(ref voice, slot, ref bus, read, got, offset, left, right);
            goesOn = got == frames;
        }

        EndUnless(ref voice, goesOn);
    }

    private void AddVoice(ref Voice voice, int slot, ref Bus bus, Span<float> read, int got, int offset, float left, float right)
    {
        var channels = voice.Format.Channels;
        var frames = read.Length / channels;
        if (voice.IsSpatial && channels > 1)
        {
            Downmix.ApplyToOne(read, got, channels, voice.Downmix);
            channels = 1;
        }
        else if (voice.Downmix is { } downmix)
        {
            Downmix.Apply(read, got, channels, downmix);
            channels = Channels;
        }

        AddSends(voice, slot, read[..(frames * channels)], got, offset, channels);
        if (left == 0 && right == 0 && voice.Left == 0 && voice.Right == 0)
        {
            RingOut(ref voice, slot, ref bus);
            return;
        }

        if (voice.IsSpatial && _spatializer != null)
        {
            var gain = PannedGain(left, right);
            var step = (PannedGain(voice.Left, voice.Right) - gain) / frames;
            _placed.AsSpan().Clear();
            for (var frame = 0; frame < got; frame++)
            {
                gain += step;
                _placed[offset + frame] = read[frame] * gain;
            }

            if (Spatialize(ref voice, slot, ref bus))
            {
                if (voice.IsPanned)
                {
                    // Played before the spatializer was set: its pan goes as what is made of it comes.
                    AddRamped(read, bus.Samples.AsSpan(offset * Channels, got * Channels), channels, left, right,
                        -left / frames, -right / frames);
                    voice.IsPanned = false;
                }

                return;
            }
        }

        voice.IsPanned = true;
        PrepareBus(ref bus);
        AddRamped(read, bus.Samples.AsSpan(offset * Channels, got * Channels), channels, left, right,
            (voice.Left - left) / frames, (voice.Right - right) / frames);
    }

    private static float PannedGain(float left, float right) => MathF.Sqrt(left * left + right * right);

    private static void EndUnless(ref Voice voice, bool goesOn)
    {
        var ends = !goesOn || voice.Stopping && !voice.Fade.IsMoving;
        voice.IsRingingOut = ends && voice.IsSpatialized;
        voice.Ended = ends && !voice.IsSpatialized;
    }

    private void RingOut(ref Voice voice, int slot, ref Bus bus)
    {
        if (voice.IsSpatialized)
        {
            _placed.AsSpan().Clear();
            Spatialize(ref voice, slot, ref bus);
            voice.IsSpatialized = false;
        }
    }

    private bool Spatialize(ref Voice voice, int slot, ref Bus bus)
    {
        _placedOutput.AsSpan().Clear();
        try
        {
            _spatializer.Process(new SpatialBlock(_placed, _placedOutput, slot, !voice.IsSpatialized,
                _spaces[slot].Direction, _spaces[slot].Distance, _spaces[slot].Place.Occlusion));
        }
        catch (Exception e)
        {
            DropSpatializer(e.Message);
            return false;
        }

        voice.IsSpatialized = true;
        PrepareBus(ref bus);
        AddBlock(_placedOutput, bus.Samples, voice.IsPanned ? 0 : 1, 1);
        return true;
    }

    private void DropSpatializer(string problem)
    {
        SetSpatializer(null, _spatializerSet);
        Volatile.Write(ref _droppedSpatializerSet, _spatializerSet);
        Volatile.Write(ref _processorProblem, problem);
    }

    private void SetSpatializer(ISpatializer spatializer, int set)
    {
        _spatializer = spatializer;
        _spatializerSet = set;
        for (var index = 0; index < _activeCount; index++)
        {
            _voices[_active[index]].IsSpatialized = false;
        }
    }

    // Made every block it plays, heard or not: what makes it goes on in time. The game's code: one that throws ends its
    // voice, the output going on without it.
    private void MixGenerated(ref Voice voice, int slot, ref Bus bus, int offset, int frames, float left, float right)
    {
        var channels = voice.Format.Channels;
        var read = _read.AsSpan(0, frames * channels);
        read.Clear();
        bool goesOn;
        try
        {
            goesOn = voice.Generator.Generate(new AudioBlock(read, channels, _frame + offset, 1, 1));
        }
        catch (Exception e)
        {
            Volatile.Write(ref _processorProblem, e.Message);
            voice.Ended = true;
            return;
        }

        if (left != 0 || right != 0 || voice.Left != 0 || voice.Right != 0 || IsSending(voice, slot))
        {
            AddVoice(ref voice, slot, ref bus, read, frames, offset, left, right);
        }
        else
        {
            RingOut(ref voice, slot, ref bus);
        }

        EndUnless(ref voice, goesOn);
    }

    // Where it is from the listener: how loud, where across, and the Doppler shift.
    private float Locate(ref Voice voice, ref VoiceSpace space)
    {
        var position = space.Place.Position;
        var distance = position.Length();
        voice.SpaceGain = space.Settings.Attenuation.GainAt(distance);
        voice.SpacePan = 0;
        space.Distance = distance;
        space.Direction = Vector3F.Zero;
        if (!(distance > 1e-6f))
        {
            return 1;
        }

        var toVoice = position / distance;
        // The listener's axes and the facing are of length 1, or the facing none.
        space.Direction = new Vector3F(Vector3F.Dot(toVoice, _listener.Right), Vector3F.Dot(toVoice, _listener.Up),
            Vector3F.Dot(toVoice, _listener.Forward));
        voice.SpacePan = Math.Clamp(space.Direction.X, -1, 1);
        var facing = space.Place.Facing;
        if (facing != Vector3F.Zero)
        {
            var cosine = Math.Clamp(-Vector3F.Dot(toVoice, facing), -1, 1);
            voice.SpaceGain *= space.Settings.Cone.GainAt(MathF.Acos(cosine) * DegreesPerRadian);
        }

        // Toward each other along the line between, it is higher. A third to three times at most: what is faster
        // than half of sound's speed is a jump, not a move.
        var scale = space.Settings.DopplerScale;
        var most = _speedOfSound / 2;
        var listener = Math.Clamp(Vector3F.Dot(_listener.Velocity, toVoice) * scale, -most, most);
        var source = Math.Clamp(Vector3F.Dot(space.Place.Velocity, toVoice) * scale, -most, most);
        return (_speedOfSound + listener) / (_speedOfSound + source);
    }

    private static void SetGains(ref Voice voice)
    {
        var gain = voice.Selected ? voice.Volume.Value * voice.Fade.Value : 0;
        if (voice.IsSpatial)
        {
            gain *= voice.SpaceGain;
        }

        if (voice.Format.Channels == 1 || voice.IsSpatial)
        {
            var angle = ((voice.IsSpatial ? voice.SpacePan : voice.Pan) + 1) * (MathF.PI / 4);
            voice.Left = gain * MathF.Cos(angle);
            voice.Right = gain * MathF.Sin(angle);
        }
        else
        {
            voice.Left = gain * Math.Min(1, 1 - voice.Pan);
            voice.Right = gain * Math.Min(1, 1 + voice.Pan);
        }
    }

    private static void PrepareBus(ref Bus bus)
    {
        if (!bus.HasSamples)
        {
            bus.Samples.AsSpan().Clear();
            bus.HasSamples = true;
        }
    }

    private static void AddRamped(ReadOnlySpan<float> source, Span<float> target, int channels, float left, float right,
        float leftStep, float rightStep)
    {
        for (var frame = 0; frame < target.Length / Channels; frame++)
        {
            left += leftStep;
            right += rightStep;
            target[frame * 2] += source[frame * channels] * left;
            target[frame * 2 + 1] += source[frame * channels + channels - 1] * right;
        }
    }

    private void MixBuses()
    {
        var block = _mixed.AsSpan();
        block.Clear();
        for (var index = _busCount - 1; index >= 0; index--)
        {
            ref var bus = ref _buses[_busOrder[index]];
            // Waiting or under another's solo, it goes quiet with its voices: what a processor makes of its own too.
            var gain = bus.Muted || bus.Removing || bus.IsPaused || !bus.IsHeard ? 0 : bus.Volume.Value;
            // Its children were added into it before it. Its processor works on that, silence too, until it is turned
            // down for a wait: then it is held where it was.
            if (bus.Processor != null && (!bus.IsPaused || bus.Gain != 0))
            {
                PrepareBus(ref bus);
                Process(ref bus, _busOrder[index], gain);
            }

            // What went into it before its gain.
            bus.Played?.Write(bus.HasSamples ? bus.Samples : default, BlockFrames);
            if (!bus.HadSamples)
            {
                bus.Gain = gain;
            }

            // What is heard of it, after its gain.
            bus.Recorded?.Write(bus.HasSamples ? bus.Samples : default, BlockFrames, bus.Gain, gain);

            Measure(_busOrder[index], bus.HasSamples ? bus.Samples : default, Math.Max(bus.Gain, gain));
            if (bus.HasSamples && (gain != 0 || bus.Gain != 0))
            {
                var target = block;
                if (bus.Parent >= 0)
                {
                    ref var parent = ref _buses[bus.Parent];
                    PrepareBus(ref parent);
                    target = parent.Samples;
                }

                AddBlock(bus.Samples, target, bus.Gain, gain);
            }

            // A processor held for a wait is turned up evenly again.
            bus.HadSamples = bus.HasSamples || bus.Processor != null && bus.IsPaused;
            bus.HasSamples = false;
            bus.Gain = gain;
        }
    }

    private void Measure(int slot, ReadOnlySpan<float> samples, float gain)
    {
        var loudest = Vector<float>.Zero;
        var vectors = MemoryMarshal.Cast<float, Vector<float>>(samples);
        foreach (var vector in vectors)
        {
            loudest = Vector.Max(loudest, Vector.Abs(vector));
        }

        float left = 0, right = 0;
        for (var lane = 0; lane < Vector<float>.Count; lane += Channels)
        {
            left = Math.Max(left, loudest[lane]);
            right = Math.Max(right, loudest[lane + 1]);
        }

        for (var index = vectors.Length * Vector<float>.Count; index + 1 < samples.Length; index += Channels)
        {
            left = Math.Max(left, Math.Abs(samples[index]));
            right = Math.Max(right, Math.Abs(samples[index + 1]));
        }

        ref var leftLevel = ref _levels[slot * Channels];
        ref var rightLevel = ref _levels[slot * Channels + 1];
        Volatile.Write(ref leftLevel, Math.Max(left * gain, leftLevel * LevelFall));
        Volatile.Write(ref rightLevel, Math.Max(right * gain, rightLevel * LevelFall));
    }

    // The game's code: one that throws is taken off, and the bus and the output go on without it.
    private void Process(ref Bus bus, int slot, float gain)
    {
        try
        {
            // From where it was, as the block is added at; at once where nothing was added.
            var start = bus.HadSamples ? bus.Gain : gain;
            bus.Processor.Process(new AudioBlock(bus.Samples, Channels, _frame, start, gain));
        }
        catch (Exception e)
        {
            // Told to the game, once for the slot until it is taken.
            if (Interlocked.Exchange(ref _droppedSets[slot], bus.ProcessorSet) == 0)
            {
                _droppedSlots.Add(slot);
            }

            bus.Processor = null;
            bus.Samples.AsSpan().Clear();
            Volatile.Write(ref _processorProblem, e.Message);
        }
    }

    /// <summary>A processor taken off for throwing: the bus slot it was on, and the setting it came with.</summary>
    public bool TryTakeDropped(out int slot, out int set)
    {
        if (!_droppedSlots.TryTake(out slot))
        {
            set = 0;
            return false;
        }

        set = Interlocked.Exchange(ref _droppedSets[slot], 0);
        return true;
    }

    private static void AddBlock(ReadOnlySpan<float> source, Span<float> target, float from, float to)
    {
        if (from != to)
        {
            var step = (to - from) * Channels / source.Length;
            AddRamped(source, target, Channels, from, from, step, step);
            return;
        }

        var sourceVectors = MemoryMarshal.Cast<float, Vector<float>>(source);
        var targetVectors = MemoryMarshal.Cast<float, Vector<float>>(target);
        for (var index = 0; index < sourceVectors.Length; index++)
        {
            targetVectors[index] += sourceVectors[index] * to;
        }

        for (var index = sourceVectors.Length * Vector<float>.Count; index < source.Length; index++)
        {
            target[index] += source[index] * to;
        }
    }

    private void ForgetEnded()
    {
        for (var index = _activeCount - 1; index >= 0; index--)
        {
            var slot = _active[index];
            if (_voices[slot].Ended || _buses[_voices[slot].Bus].Removing)
            {
                if (_voices[slot].Stream is { } stream)
                {
                    stream.Release();
                    _streamer.Wake();
                }

                _voices[slot] = default;
                _active[index] = _active[--_activeCount];
                _endedVoices.Add(slot);
            }
        }
    }

    /// <summary>Drops the voices of generated sounds, the engine about to dispose their generators: an output still
    /// playing goes on with the rest.</summary>
    public void ForgetGenerated()
    {
        for (var index = _activeCount - 1; index >= 0; index--)
        {
            var slot = _active[index];
            if (_voices[slot].Generator != null)
            {
                _voices[slot] = default;
                _active[index] = _active[--_activeCount];
            }
        }
    }

    // After a block that ended in silence.
    private void ForgetRemoved()
    {
        var remaining = 0;
        for (var index = 0; index < _busCount; index++)
        {
            var slot = _busOrder[index];
            if (_buses[slot].Removing)
            {
                // What the game gave it is let go of with it, not when its slot is taken again.
                _buses[slot].Processor = null;
                _buses[slot].Played = null;
                _buses[slot].Recorded = null;
                ForgetSendsTo(slot);
                _removedBuses.Add(slot);
            }
            else
            {
                _busOrder[remaining++] = slot;
            }
        }

        _busCount = remaining;
    }

    private void ForgetSendsTo(int bus)
    {
        for (var index = 0; index < _activeCount; index++)
        {
            foreach (ref var send in SendsOf(_active[index]))
            {
                if (send.NextBus == bus)
                {
                    send = default;
                }
                else if (send.Bus == bus)
                {
                    send.Bus = send.NextBus;
                    send.Gain = 0;
                }
            }
        }
    }
}
