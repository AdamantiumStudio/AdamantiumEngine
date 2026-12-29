using System.Text;

namespace Adamantium.Pulsar.Encoders;

/// <summary>An ID3v2.4 tag of the title, artist and album: TIT2, TPE1 and TALB, their text UTF-8, sizes synchsafe. UTF-8
/// has no byte that could be taken for a frame's sync, so nothing is unsynchronized.</summary>
internal static class Id3TagWriter
{
    private const int HeaderLength = 10;
    private const byte Utf8 = 3;

    public static void Write(Stream stream, SoundTags tags)
    {
        var body = new MemoryStream();
        WriteText(body, "TIT2"u8, tags.Title);
        WriteText(body, "TPE1"u8, tags.Artist);
        WriteText(body, "TALB"u8, tags.Album);
        Span<byte> header = stackalloc byte[HeaderLength];
        "ID3"u8.CopyTo(header);
        header[3] = 4;
        header[4] = 0;
        header[5] = 0;
        WriteSynchsafe(header[6..], (int)body.Length);
        stream.Write(header);
        stream.Write(body.GetBuffer(), 0, (int)body.Length);
    }

    private static void WriteText(Stream body, ReadOnlySpan<byte> id, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        Span<byte> header = stackalloc byte[HeaderLength];
        id.CopyTo(header);
        WriteSynchsafe(header[4..], bytes.Length + 1);
        body.Write(header);
        body.WriteByte(Utf8);
        body.Write(bytes);
    }

    private static void WriteSynchsafe(Span<byte> target, int value)
    {
        target[0] = (byte)(value >> 21 & 0x7F);
        target[1] = (byte)(value >> 14 & 0x7F);
        target[2] = (byte)(value >> 7 & 0x7F);
        target[3] = (byte)(value & 0x7F);
    }
}
