using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Adamantium.Pulsar.Tests;

/// <summary>WAV files made of samples.</summary>
internal static class WavFiles
{
    public static byte[] Floats(int rate, int channels, float[] samples)
    {
        byte[] data = [.. MemoryMarshal.AsBytes(samples.AsSpan())];
        byte[] body =
        [
            .. Encoding.ASCII.GetBytes("WAVEfmt "), 16, 0, 0, 0, 3, 0, (byte)channels, 0, .. BitConverter.GetBytes(rate),
            .. BitConverter.GetBytes(rate * channels * 4), (byte)(channels * 4), 0, 32, 0,
            .. Encoding.ASCII.GetBytes("data"), .. BitConverter.GetBytes(data.Length), .. data,
        ];
        return [.. Encoding.ASCII.GetBytes("RIFF"), .. BitConverter.GetBytes(body.Length), .. body];
    }

    /// <summary>A quiet tone of 48 kHz, of two channels, with <paramref name="title"/> in its LIST INFO tags.</summary>
    public static byte[] Tone(double seconds, string title)
    {
        const int rate = 48000;
        var samples = new float[(int)(rate * seconds) * 2];
        for (var at = 0; at < samples.Length; at++)
        {
            samples[at] = (float)(0.25 * Math.Sin(2 * Math.PI * 440 * (at / 2) / rate));
        }

        var file = Floats(rate, 2, samples);
        var text = Encoding.UTF8.GetBytes(title + "\0");
        var list = new byte[20 + text.Length + (text.Length & 1)];
        "LIST"u8.CopyTo(list);
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(4), list.Length - 8);
        "INFOINAM"u8.CopyTo(list.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(16), text.Length);
        text.CopyTo(list.AsSpan(20));
        const int afterFormat = 12 + 8 + 16;
        byte[] tagged = [.. file.AsSpan(0, afterFormat), .. list, .. file.AsSpan(afterFormat)];
        BinaryPrimitives.WriteInt32LittleEndian(tagged.AsSpan(4), tagged.Length - 8);
        return tagged;
    }
}
