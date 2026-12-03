using System.Buffers.Binary;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar;

/// <summary>Opus (RFC 6716) at 48 kHz, as its identification header (RFC 7845, 5.1) describes the stream: each packet's
/// streams - one, or as mapping family 1 or 255 has them, several of one or two channels - mapped to the channels out,
/// with the header's output gain. The pre-skip the header names is its container's to pass by.</summary>
public sealed class OpusPacketDecoder : ISoundPacketDecoder
{
    private const int LongestPacket = 5760;

    private readonly int _channels;
    private readonly int _coupled;
    private readonly byte[] _mapping;
    private readonly OpusDecoder[] _streams;
    private readonly float[][] _decoded;
    private readonly int[] _outputOrder;
    private readonly float _gain;

    /// <param name="head">The identification header, "OpusHead" and on: of a version before 16, mapping family 0 of one
    /// or two channels, or 1 or 255 of up to eight.</param>
    /// <exception cref="InvalidDataException">It is not such a header, or is damaged.</exception>
    public OpusPacketDecoder(ReadOnlySpan<byte> head)
    {
        if (!IsReadable(head))
        {
            throw new InvalidDataException(
                "The Opus stream's identification header is of a version, a channel mapping or a number of channels not read.");
        }

        _channels = head[9];
        var gain = BinaryPrimitives.ReadInt16LittleEndian(head[16..]);
        var family = head[18];
        int streams;
        if (family == 0)
        {
            streams = 1;
            _coupled = _channels - 1;
            _mapping = _channels == 1 ? [0] : [0, 1];
        }
        else
        {
            streams = head[19];
            _coupled = head[20];
            _mapping = head.Slice(21, _channels).ToArray();
            if (streams == 0 || _coupled > streams || streams + _coupled > 255 ||
                _mapping.Any(index => index != 255 && index >= streams + _coupled))
            {
                throw new InvalidDataException(
                    "The Opus stream is damaged: its channel mapping names streams there are not.");
            }
        }

        _outputOrder = family == 1 ? VorbisChannels.SpeakerIndices(_channels) : [.. Enumerable.Range(0, _channels)];
        _streams = [.. Enumerable.Range(0, streams).Select(stream => new OpusDecoder(stream < _coupled ? 2 : 1))];
        _decoded = [.. Enumerable.Range(0, streams).Select(stream => new float[LongestPacket * (stream < _coupled ? 2 : 1)])];
        _gain = (float)Math.Pow(10, gain / (20.0 * 256));
        Format = new AudioFormat(48000, _channels);
        PreSkip = BinaryPrimitives.ReadUInt16LittleEndian(head[10..]);
    }

    public AudioFormat Format { get; }

    public int MostFramesPerPacket => LongestPacket;

    /// <summary>The frames at the stream's beginning that are not its sound, as the header says.</summary>
    public int PreSkip { get; }

    /// <summary>Whether <paramref name="packet"/>, a first one, is Opus's identification header.</summary>
    internal static bool IsOpus(ReadOnlySpan<byte> packet) => packet.StartsWith("OpusHead"u8);

    /// <summary>Whether <paramref name="packet"/> is the identification header of a stream this decodes.</summary>
    internal static bool IsReadable(ReadOnlySpan<byte> packet) =>
        IsOpus(packet) && packet.Length >= 19 && packet[8] < 16 && packet[9] > 0 && (packet[18] switch
        {
            0 => packet[9] <= 2,
            1 or 255 => packet[9] <= AudioFormat.MostChannels && packet.Length >= 21 + packet[9],
            _ => false,
        });

    public int Decode(ReadOnlySpan<byte> packet, Span<float> samples)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(samples.Length, LongestPacket * _channels, nameof(samples));
        // A header begins with a byte that would be read as a packet's first.
        var count = OpusDecoder.SamplesOf(packet);
        if (count <= 0 || count > LongestPacket || packet.StartsWith("OpusHead"u8) || packet.StartsWith("OpusTags"u8))
        {
            return 0;
        }

        var target = samples[..(count * _channels)];
        if (!DecodeStreams(packet, count, target))
        {
            target.Clear();
        }

        return count;
    }

    public void Reset()
    {
        foreach (var stream in _streams)
        {
            stream.Reset();
        }
    }

    public void Dispose()
    {
    }

    // Each stream of the packet, then the channels out from them; false where one is damaged.
    private bool DecodeStreams(ReadOnlySpan<byte> packet, int count, Span<float> target)
    {
        var at = 0;
        for (var stream = 0; stream < _streams.Length; stream++)
        {
            var isLast = stream == _streams.Length - 1;
            var length = isLast ? packet.Length - at : OpusDecoder.LengthOf(packet[at..], true);
            if (length <= 0 || at + length > packet.Length ||
                _streams[stream].Decode(packet.Slice(at, length), _decoded[stream], !isLast) != count)
            {
                return false;
            }

            at += length;
        }

        for (var channel = 0; channel < _channels; channel++)
        {
            var index = _mapping[channel];
            var output = _outputOrder[channel];
            if (index == 255)
            {
                for (var sample = 0; sample < count; sample++)
                {
                    target[sample * _channels + output] = 0;
                }

                continue;
            }

            var isCoupled = index < 2 * _coupled;
            var decoded = _decoded[isCoupled ? index / 2 : index - _coupled];
            var width = isCoupled ? 2 : 1;
            var offset = isCoupled ? index & 1 : 0;
            for (var sample = 0; sample < count; sample++)
            {
                target[sample * _channels + output] = decoded[sample * width + offset] * _gain;
            }
        }

        return true;
    }
}
