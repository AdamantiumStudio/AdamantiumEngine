using System.Buffers.Binary;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>The first frame, which holds no sound: "Info", then - where the stream seeks - the frames, the bytes and
/// where each hundredth of the file begins; then the coder's name, how it coded, its lowpass and bitrate, the samples the
/// decoder drops at the start and at the end, 12 bits each, and the file's bytes. It is written as it begins and again
/// once the file is finished, where the stream can go back to it.</summary>
internal sealed partial class Mp3Encoder
{
    private const int TagLength = 36;
    private const int TableOfContents = 100;

    private readonly byte[] _infoFrame;

    private byte[] InfoFrame()
    {
        var needed = Mp3FrameHeader.Length + _sideInfoLength + 8 + (_stream.CanSeek ? 8 + TableOfContents : 0) + TagLength;
        var index = 1;
        while (HeaderOf(index, false).FrameLength < needed)
        {
            index++;
        }

        var frame = new byte[HeaderOf(index, false).FrameLength];
        HeaderOf(index, false).WriteTo(frame);
        WriteInfo(frame, 0);
        return frame;
    }

    private void WriteInfo(byte[] frame, long bytes)
    {
        var tag = frame.AsSpan(Mp3FrameHeader.Length + _sideInfoLength);
        var seeks = _stream.CanSeek;
        "Info"u8.CopyTo(tag);
        BinaryPrimitives.WriteUInt32BigEndian(tag[4..], seeks ? 7u : 0u);
        var at = 8;
        if (seeks)
        {
            BinaryPrimitives.WriteUInt32BigEndian(tag[at..], (uint)_frames);
            BinaryPrimitives.WriteUInt32BigEndian(tag[(at + 4)..], (uint)bytes);
            for (var hundredth = 0; hundredth < TableOfContents; hundredth++)
            {
                tag[at + 8 + hundredth] = (byte)(hundredth * 256 / TableOfContents);
            }

            at += 8 + TableOfContents;
        }

        var coder = tag.Slice(at, TagLength);
        coder.Clear();
        "Pulsar"u8.CopyTo(coder);
        coder[9] = 1;
        coder[10] = (byte)Math.Min(255, _lowpass * Format.SampleRate / 2 / Granule / 100);
        coder[20] = (byte)Math.Min(255, HeaderOf(_bitrateIndex, false).Bitrate / 1000);
        var padding = _finished ? (int)Math.Clamp(_frames * FrameSamples - Delay - Frames, 0, 4095) : 0;
        coder[21] = Delay >> 4;
        coder[22] = (byte)((Delay & 15) << 4 | padding >> 8);
        coder[23] = (byte)padding;
        BinaryPrimitives.WriteUInt32BigEndian(coder[28..], (uint)bytes);
    }
}
