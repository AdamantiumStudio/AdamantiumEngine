using System.Buffers.Binary;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar;

/// <summary>Vorbis I, from the specification, as its three headers describe the stream: each audio packet a block of
/// floors and residues coupled, transformed, windowed and overlapped with the one before. The first packet after the
/// beginning or <see cref="Reset"/> gives no samples: it only begins the overlap. Where the samples are in the sound is
/// their container's to say.</summary>
public sealed class VorbisPacketDecoder : ISoundPacketDecoder
{
    private readonly int _channels;
    private readonly int _shortBlock;
    private readonly int _longBlock;
    private readonly VorbisCodebook[] _books;
    private readonly VorbisFloor[] _floors;
    private readonly VorbisResidue[] _residues;
    private readonly VorbisMapping[] _mappings;
    private readonly bool[] _modeLong;
    private readonly int[] _modeMappings;
    private readonly int _modeBits;
    private readonly VorbisTransform _shortTransform;
    private readonly VorbisTransform _longTransform;
    private readonly float[] _shortSlope;
    private readonly float[] _longSlope;
    private readonly int[] _speakerOrder;
    private readonly float[][] _spectra;
    private float[][] _previous;
    private float[][] _current;
    private readonly bool[] _floorUsed;
    private readonly bool[] _noResidue;
    private int _previousBlock;

    /// <param name="identification">The identification header, from its type and "vorbis" on.</param>
    /// <param name="comments">The comment header: its container's to read; checked only to be one.</param>
    /// <param name="setup">The setup header.</param>
    /// <exception cref="InvalidDataException">A header is not the one named, or is damaged.</exception>
    public VorbisPacketDecoder(ReadOnlySpan<byte> identification, ReadOnlySpan<byte> comments, ReadOnlySpan<byte> setup)
    {
        // 4.2.2, after the packet's type and "vorbis": version, channels, rate, three bit rates, block sizes.
        var identity = BodyOf(identification, 1);
        BodyOf(comments, 3);
        if (identity.Length < 23)
        {
            throw Damaged("its identification is cut short");
        }

        _channels = identity[4];
        var rate = BinaryPrimitives.ReadInt32LittleEndian(identity[5..]);
        _shortBlock = 1 << (identity[21] & 15);
        _longBlock = 1 << (identity[21] >> 4);
        if (_channels > AudioFormat.MostChannels)
        {
            throw new InvalidDataException(
                $"The Vorbis stream has {_channels} channels; no more than {AudioFormat.MostChannels} are read.");
        }

        if (BinaryPrimitives.ReadInt32LittleEndian(identity) != 0 || _channels == 0 || rate <= 0 ||
            rate > AudioFormat.HighestRate || _shortBlock < 64 || _longBlock > 8192 || _shortBlock > _longBlock ||
            (identity[22] & 1) == 0)
        {
            throw Damaged("its identification is of no stream this decoder reads");
        }

        Format = new AudioFormat(rate, _channels);
        var bits = new VorbisBits(BodyOf(setup, 5));
        _books = new VorbisCodebook[bits.Read(8) + 1];
        for (var book = 0; book < _books.Length; book++)
        {
            _books[book] = VorbisCodebook.Read(ref bits);
        }

        for (var times = bits.Read(6) + 1; times > 0; times--)
        {
            if (bits.Read(16) != 0)
            {
                throw Damaged("its setup has a time transform");
            }
        }

        _floors = new VorbisFloor[bits.Read(6) + 1];
        for (var floor = 0; floor < _floors.Length; floor++)
        {
            _floors[floor] = bits.Read(16) switch
            {
                0 => new VorbisFloor0(ref bits, _books, _channels),
                1 => new VorbisFloor1(ref bits, _books, _channels),
                _ => throw Damaged("a floor is of a type there is not"),
            };
        }

        _residues = new VorbisResidue[bits.Read(6) + 1];
        for (var residue = 0; residue < _residues.Length; residue++)
        {
            var type = (int)bits.Read(16);
            _residues[residue] = type <= 2
                ? new VorbisResidue(ref bits, type, _books, _channels, _longBlock / 2)
                : throw Damaged("a residue is of a type there is not");
        }

        _mappings = new VorbisMapping[bits.Read(6) + 1];
        for (var mapping = 0; mapping < _mappings.Length; mapping++)
        {
            _mappings[mapping] = ReadMapping(ref bits);
        }

        var modes = (int)bits.Read(6) + 1;
        _modeLong = new bool[modes];
        _modeMappings = new int[modes];
        for (var mode = 0; mode < modes; mode++)
        {
            _modeLong[mode] = bits.ReadFlag();
            if (bits.Read(16) != 0 || bits.Read(16) != 0)
            {
                throw Damaged("a mode is of a window or transform there is not");
            }

            _modeMappings[mode] = (int)bits.Read(8);
            if (_modeMappings[mode] >= _mappings.Length)
            {
                throw Damaged("a mode names a mapping there is not");
            }
        }

        if (!bits.ReadFlag() || bits.IsEnded)
        {
            throw Damaged("its setup does not end as one");
        }

        _modeBits = VorbisCodebook.ILog(modes - 1);
        _shortTransform = new VorbisTransform(_shortBlock);
        _longTransform = _shortBlock == _longBlock ? _shortTransform : new VorbisTransform(_longBlock);
        _shortSlope = SlopeOf(_shortBlock / 2);
        _longSlope = SlopeOf(_longBlock / 2);
        _speakerOrder = VorbisChannels.SpeakerIndices(_channels);
        _spectra = NewChannels(_longBlock / 2);
        _previous = NewChannels(_longBlock);
        _current = NewChannels(_longBlock);
        _floorUsed = new bool[_channels];
        _noResidue = new bool[_channels];
    }

    public AudioFormat Format { get; }

    public int MostFramesPerPacket => _longBlock / 2;

    public int Decode(ReadOnlySpan<byte> packet, Span<float> samples)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(samples.Length, MostFramesPerPacket * _channels, nameof(samples));
        return DecodePacket(packet, samples);
    }

    public void Reset() => _previousBlock = 0;

    public void Dispose()
    {
    }

    // A header's body after its type and "vorbis".
    private static ReadOnlySpan<byte> BodyOf(ReadOnlySpan<byte> packet, int type) =>
        packet.Length >= 7 && packet[0] == type && packet[1..].StartsWith("vorbis"u8)
            ? packet[7..]
            : throw Damaged("its headers are not in their order");

    private VorbisMapping ReadMapping(ref VorbisBits setup)
    {
        if (setup.Read(16) != 0)
        {
            throw Damaged("a mapping is of a type there is not");
        }

        var submaps = setup.ReadFlag() ? (int)setup.Read(4) + 1 : 1;
        var steps = setup.ReadFlag() ? (int)setup.Read(8) + 1 : 0;
        var magnitudes = new int[steps];
        var angles = new int[steps];
        var channelBits = VorbisCodebook.ILog(_channels - 1);
        for (var step = 0; step < steps; step++)
        {
            magnitudes[step] = (int)setup.Read(channelBits);
            angles[step] = (int)setup.Read(channelBits);
            if (magnitudes[step] == angles[step] || magnitudes[step] >= _channels || angles[step] >= _channels)
            {
                throw Damaged("a mapping couples channels there are not");
            }
        }

        if (setup.Read(2) != 0)
        {
            throw Damaged("a mapping's reserved field is not zero");
        }

        var mux = new int[_channels];
        if (submaps > 1)
        {
            for (var channel = 0; channel < _channels; channel++)
            {
                mux[channel] = (int)setup.Read(4);
                if (mux[channel] >= submaps)
                {
                    throw Damaged("a channel is of a submap there is not");
                }
            }
        }

        var floors = new int[submaps];
        var residues = new int[submaps];
        for (var submap = 0; submap < submaps; submap++)
        {
            setup.Read(8);
            floors[submap] = (int)setup.Read(8);
            residues[submap] = (int)setup.Read(8);
            if (floors[submap] >= _floors.Length || residues[submap] >= _residues.Length)
            {
                throw Damaged("a submap names a floor or residue there is not");
            }
        }

        var channels = Enumerable.Range(0, submaps)
            .Select(submap => Enumerable.Range(0, _channels).Where(channel => mux[channel] == submap).ToArray()).ToArray();
        return new VorbisMapping
        {
            Magnitudes = magnitudes,
            Angles = angles,
            Mux = mux,
            SubmapFloors = floors,
            SubmapResidues = residues,
            SubmapChannels = channels,
            // Filled with the spectra when they are made: the same arrays for every packet.
            SubmapVectors = [.. channels.Select(list => new float[list.Length][])],
            SubmapSkipped = [.. channels.Select(list => new bool[list.Length])],
        };
    }

    // 4.3: the packet's samples into the target; how many, 0 for the first after a reset or one not audio.
    private int DecodePacket(ReadOnlySpan<byte> packet, Span<float> target)
    {
        var bits = new VorbisBits(packet);
        if (bits.ReadFlag())
        {
            return 0;
        }

        var mode = (int)bits.Read(_modeBits);
        if (mode >= _modeLong.Length)
        {
            return 0;
        }

        var isLong = _modeLong[mode];
        var block = isLong ? _longBlock : _shortBlock;
        var previousLong = isLong && bits.ReadFlag();
        var nextLong = isLong && bits.ReadFlag();
        if (bits.IsEnded)
        {
            return 0;
        }

        var mapping = _mappings[_modeMappings[mode]];
        var half = block / 2;
        for (var channel = 0; channel < _channels; channel++)
        {
            var floor = _floors[mapping.SubmapFloors[mapping.Mux[channel]]];
            _floorUsed[channel] = floor.Read(ref bits, _books, channel);
            _noResidue[channel] = !_floorUsed[channel];
        }

        // The packet's end within the floors: all its channels silent.
        if (bits.IsEnded)
        {
            Array.Clear(_floorUsed);
            Array.Fill(_noResidue, true);
        }

        for (var step = 0; step < mapping.Magnitudes.Length; step++)
        {
            var magnitude = mapping.Magnitudes[step];
            var angle = mapping.Angles[step];
            if (!_noResidue[magnitude] || !_noResidue[angle])
            {
                _noResidue[magnitude] = _noResidue[angle] = false;
            }
        }

        for (var submap = 0; submap < mapping.SubmapChannels.Length; submap++)
        {
            var channels = mapping.SubmapChannels[submap];
            var vectors = mapping.SubmapVectors[submap];
            var skipped = mapping.SubmapSkipped[submap];
            for (var at = 0; at < channels.Length; at++)
            {
                vectors[at] = _spectra[channels[at]];
                skipped[at] = _noResidue[channels[at]];
            }

            _residues[mapping.SubmapResidues[submap]].Decode(ref bits, _books, vectors, skipped, channels.Length, half);
        }

        // 4.3.5, the last step first.
        for (var step = mapping.Magnitudes.Length - 1; step >= 0; step--)
        {
            var magnitudes = _spectra[mapping.Magnitudes[step]];
            var angles = _spectra[mapping.Angles[step]];
            for (var index = 0; index < half; index++)
            {
                var m = magnitudes[index];
                var a = angles[index];
                if (m > 0)
                {
                    (magnitudes[index], angles[index]) = a > 0 ? (m, m - a) : (m + a, m);
                }
                else
                {
                    (magnitudes[index], angles[index]) = a > 0 ? (m, m + a) : (m - a, m);
                }
            }
        }

        var transform = isLong ? _longTransform : _shortTransform;
        for (var channel = 0; channel < _channels; channel++)
        {
            var spectrum = _spectra[channel].AsSpan(0, half);
            if (_floorUsed[channel])
            {
                _floors[mapping.SubmapFloors[mapping.Mux[channel]]].Apply(channel, spectrum);
            }
            else
            {
                spectrum.Clear();
            }

            var samples = _current[channel].AsSpan(0, block);
            transform.Inverse(spectrum, samples);
            Window(samples, isLong, previousLong, nextLong);
        }

        var count = _previousBlock == 0 ? 0 : _previousBlock / 4 + block / 4;
        if (count > 0)
        {
            Overlap(block, count, target);
        }

        (_previous, _current) = (_current, _previous);
        _previousBlock = block;
        return count;
    }

    // 4.3.1: zero before the left slope, the slope, one, the right slope, zero after; a long block's slope beside a
    // short one is the short one's.
    private void Window(Span<float> samples, bool isLong, bool previousLong, bool nextLong)
    {
        var block = samples.Length;
        var leftHalf = isLong && !previousLong ? _shortBlock / 2 : block / 2;
        var rightHalf = isLong && !nextLong ? _shortBlock / 2 : block / 2;
        var leftStart = block / 4 - leftHalf / 2;
        var rightStart = block * 3 / 4 - rightHalf / 2;
        var left = leftHalf == _longBlock / 2 ? _longSlope : _shortSlope;
        var right = rightHalf == _longBlock / 2 ? _longSlope : _shortSlope;
        samples[..leftStart].Clear();
        for (var index = 0; index < leftHalf; index++)
        {
            samples[leftStart + index] *= left[index];
        }

        for (var index = 0; index < rightHalf; index++)
        {
            samples[rightStart + index] *= right[rightHalf - 1 - index];
        }

        samples[(rightStart + rightHalf)..].Clear();
    }

    // 4.3.8: from the previous block's middle to this one's, the previous block's right part and this one's left
    // added; in the speakers' order.
    private void Overlap(int block, int count, Span<float> target)
    {
        var previousBlock = _previousBlock;
        var shift = previousBlock / 4 - block / 4;
        for (var channel = 0; channel < _channels; channel++)
        {
            var previous = _previous[channel];
            var current = _current[channel];
            var output = _speakerOrder[channel];
            for (var index = 0; index < count; index++)
            {
                var atPrevious = previousBlock / 2 + index;
                var atCurrent = index - shift;
                var value = (atPrevious < previousBlock ? previous[atPrevious] : 0) + (atCurrent >= 0 ? current[atCurrent] : 0);
                target[index * _channels + output] = value;
            }
        }
    }

    private float[][] NewChannels(int length) => [.. Enumerable.Range(0, _channels).Select(_ => new float[length])];

    // sin(pi/2 sin^2((i + 1/2) / n * pi/2)), the rising half of the Vorbis window, of n values.
    private static float[] SlopeOf(int length) =>
        [.. Enumerable.Range(0, length).Select(index =>
            (float)Math.Sin(Math.PI / 2 * Math.Pow(Math.Sin((index + 0.5) / length * Math.PI / 2), 2)))];

    private static InvalidDataException Damaged(string how) => new($"The Vorbis stream is damaged: {how}.");
}
