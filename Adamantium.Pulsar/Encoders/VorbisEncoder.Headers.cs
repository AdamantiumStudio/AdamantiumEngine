using System.Buffers.Binary;
using System.Text;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>The three headers (Vorbis I, 4.2): the identification, the comments of the tags, and the setup - the
/// codebooks, a floor, residue and mapping for each block size, the short one's mode first.</summary>
internal sealed partial class VorbisEncoder
{
    private const string Vendor = "Adamantium Pulsar";

    private byte[] Identification()
    {
        var header = new byte[30];
        header[0] = 1;
        "vorbis"u8.CopyTo(header.AsSpan(1));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(7), 0);
        header[11] = (byte)_channels;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), Format.SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(20), _bitrate);
        header[28] = (byte)(int.Log2(LongBlock) << 4 | int.Log2(ShortBlock));
        header[29] = 1;
        return header;
    }

    private static byte[] Comments(SoundTags tags)
    {
        var comments = new List<string>();
        if (!string.IsNullOrEmpty(tags.Title))
        {
            comments.Add("TITLE=" + tags.Title);
        }

        if (!string.IsNullOrEmpty(tags.Artist))
        {
            comments.Add("ARTIST=" + tags.Artist);
        }

        if (!string.IsNullOrEmpty(tags.Album))
        {
            comments.Add("ALBUM=" + tags.Album);
        }

        var header = new MemoryStream();
        header.WriteByte(3);
        header.Write("vorbis"u8);
        WriteString(header, Vendor);
        Span<byte> count = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(count, comments.Count);
        header.Write(count);
        foreach (var comment in comments)
        {
            WriteString(header, comment);
        }

        header.WriteByte(1);
        return header.ToArray();
    }

    private static void WriteString(Stream header, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        header.Write(length);
        header.Write(bytes);
    }

    private byte[] Setup()
    {
        var bits = new VorbisBitWriter();
        bits.Write(5, 8);
        foreach (var letter in "vorbis"u8)
        {
            bits.Write(letter, 8);
        }

        VorbisBook[] books = [_valueBook, _patternBook, _residueBooks.Classes, .. _residueBooks.Values];
        bits.Write((uint)books.Length - 1, 8);
        foreach (var book in books)
        {
            book.WriteSetup(bits);
        }

        bits.Write(0, 6);
        bits.Write(0, 16);
        bits.Write(1, 6);
        foreach (var floor in new[] { _short.Floor, _long.Floor })
        {
            bits.Write(1, 16);
            floor.WriteSetup(bits);
        }

        bits.Write(1, 6);
        foreach (var residue in new[] { _short.Residue, _long.Residue })
        {
            bits.Write(2, 16);
            residue.WriteSetup(bits);
        }

        bits.Write(1, 6);
        for (var mapping = 0; mapping < 2; mapping++)
        {
            bits.Write(0, 16);
            bits.WriteFlag(false);
            bits.WriteFlag(_channels == 2);
            if (_channels == 2)
            {
                bits.Write(0, 8);
                bits.Write(0, 1);
                bits.Write(1, 1);
            }

            bits.Write(0, 2);
            bits.Write(0, 8);
            bits.Write((uint)mapping, 8);
            bits.Write((uint)mapping, 8);
        }

        bits.Write(1, 6);
        for (var mode = 0; mode < 2; mode++)
        {
            bits.WriteFlag(mode == 1);
            bits.Write(0, 16);
            bits.Write(0, 16);
            bits.Write((uint)mode, 8);
        }

        bits.WriteFlag(true);
        return bits.Bytes.ToArray();
    }
}
