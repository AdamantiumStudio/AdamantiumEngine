using System.Buffers.Binary;
using System.Text;

namespace Adamantium.Pulsar.Encoders;

/// <summary>WAV files of 16-bit samples, the format extensible where the speakers are not the usual left and right or
/// one; the title, artist and album in LIST INFO. Its lengths are written when it is finished, where the stream seeks;
/// else they say "as long as the file", as files written live do.</summary>
internal sealed class WavEncoder : ISoundEncoder
{
    private const int Pcm = 1;
    private const int Extensible = 0xFFFE;
    private const int SampleBytes = 2;
    private const int BufferFrames = 4096;
    private const uint Unknown = uint.MaxValue;

    private static readonly byte[] PcmFormat = [1, 0, 0, 0, 0, 0, 0x10, 0, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71];

    private readonly Stream _stream;
    private readonly byte[] _buffer;
    private readonly long _start;
    private readonly long _dataAt;
    private bool _finished;

    public WavEncoder(Stream stream, AudioFormat format, SoundTags tags)
    {
        _stream = stream;
        Format = format;
        _buffer = new byte[BufferFrames * SampleBytes * format.Channels];
        _start = stream.CanSeek ? stream.Position : 0;
        var header = Header(format, tags);
        stream.Write(header);
        _dataAt = _start + header.Length;
    }

    public AudioFormat Format { get; }

    public long Frames { get; private set; }

    public void Write(ReadOnlySpan<float> samples)
    {
        if (_finished)
        {
            throw new InvalidOperationException("The file is finished.");
        }

        var channels = Format.Channels;
        if (samples.Length % channels != 0)
        {
            throw new ArgumentException("Samples come in whole frames.", nameof(samples));
        }

        while (!samples.IsEmpty)
        {
            var count = Math.Min(samples.Length, BufferFrames * channels);
            for (var index = 0; index < count; index++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(_buffer.AsSpan(index * SampleBytes), SampleOf(samples[index]));
            }

            _stream.Write(_buffer, 0, count * SampleBytes);
            Frames += count / channels;
            samples = samples[count..];
        }
    }

    public void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        var dataLength = Frames * SampleBytes * Format.Channels;
        if ((dataLength & 1) != 0)
        {
            _stream.WriteByte(0);
        }

        if (_stream.CanSeek)
        {
            var end = _stream.Position;
            Span<byte> length = stackalloc byte[4];
            _stream.Position = _start + 4;
            BinaryPrimitives.WriteUInt32LittleEndian(length, LengthOf(end - _start - 8));
            _stream.Write(length);
            _stream.Position = _dataAt - 4;
            BinaryPrimitives.WriteUInt32LittleEndian(length, LengthOf(dataLength));
            _stream.Write(length);
            _stream.Position = end;
        }

        _stream.Flush();
    }

    public void Dispose()
    {
        _finished = true;
        _stream.Dispose();
    }

    private static short SampleOf(float sample) =>
        float.IsNaN(sample) ? (short)0 : (short)Math.Clamp(MathF.Round(sample * 32768), short.MinValue, short.MaxValue);

    private static uint LengthOf(long length) => (uint)Math.Min(length, Unknown - 1);

    private static byte[] Header(AudioFormat format, SoundTags tags)
    {
        var extensible = format.Speakers != AudioFormat.UsualFor(format.Channels) || format.Channels > 2;
        var header = new MemoryStream();
        var writer = new BinaryWriter(header);
        writer.Write("RIFF"u8);
        writer.Write(Unknown);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(extensible ? 40 : 16);
        writer.Write((ushort)(extensible ? Extensible : Pcm));
        writer.Write((ushort)format.Channels);
        writer.Write(format.SampleRate);
        writer.Write(format.SampleRate * format.Channels * SampleBytes);
        writer.Write((ushort)(format.Channels * SampleBytes));
        writer.Write((ushort)(8 * SampleBytes));
        if (extensible)
        {
            writer.Write((ushort)22);
            writer.Write((ushort)(8 * SampleBytes));
            writer.Write((uint)format.Speakers);
            writer.Write(PcmFormat);
        }

        if (!tags.IsEmpty)
        {
            WriteInfo(writer, tags);
        }

        writer.Write("data"u8);
        writer.Write(Unknown);
        return header.ToArray();
    }

    private static void WriteInfo(BinaryWriter writer, SoundTags tags)
    {
        var info = new MemoryStream();
        var list = new BinaryWriter(info);
        list.Write("INFO"u8);
        WriteText(list, "INAM"u8, tags.Title);
        WriteText(list, "IART"u8, tags.Artist);
        WriteText(list, "IPRD"u8, tags.Album);
        writer.Write("LIST"u8);
        writer.Write((uint)info.Length);
        writer.Write(info.ToArray());
    }

    private static void WriteText(BinaryWriter writer, ReadOnlySpan<byte> id, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        byte[] bytes = [.. Encoding.UTF8.GetBytes(text), 0];
        writer.Write(id);
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
        if ((bytes.Length & 1) != 0)
        {
            writer.Write((byte)0);
        }
    }
}
