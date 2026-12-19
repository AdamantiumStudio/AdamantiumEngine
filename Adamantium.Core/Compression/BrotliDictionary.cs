using System;
using System.IO;

namespace Adamantium.Core.Compression;

/// <summary>Brotli's static dictionary and its word transforms, as RFC 7932 gives them in appendices A and B.</summary>
internal static class BrotliDictionary
{
    private static readonly int[] _offsets = OffsetsOf();

    internal static byte[] Words { get; } = Load();

    internal static ReadOnlySpan<byte> BitDepths =>
        [0, 0, 0, 0, 10, 10, 11, 11, 10, 10, 10, 10, 10, 9, 9, 8, 7, 7, 8, 7, 7, 6, 6, 5, 5];

    internal static BrotliTransform[] Transforms { get; } =
    [
        new("", BrotliTransformKind.Identity, ""),
        new("", BrotliTransformKind.Identity, " "),
        new(" ", BrotliTransformKind.Identity, " "),
        new("", BrotliTransformKind.OmitFirst1, ""),
        new("", BrotliTransformKind.FermentFirst, " "),
        new("", BrotliTransformKind.Identity, " the "),
        new(" ", BrotliTransformKind.Identity, ""),
        new("s ", BrotliTransformKind.Identity, " "),
        new("", BrotliTransformKind.Identity, " of "),
        new("", BrotliTransformKind.FermentFirst, ""),
        new("", BrotliTransformKind.Identity, " and "),
        new("", BrotliTransformKind.OmitFirst2, ""),
        new("", BrotliTransformKind.OmitLast1, ""),
        new(", ", BrotliTransformKind.Identity, " "),
        new("", BrotliTransformKind.Identity, ", "),
        new(" ", BrotliTransformKind.FermentFirst, " "),
        new("", BrotliTransformKind.Identity, " in "),
        new("", BrotliTransformKind.Identity, " to "),
        new("e ", BrotliTransformKind.Identity, " "),
        new("", BrotliTransformKind.Identity, "\""),
        new("", BrotliTransformKind.Identity, "."),
        new("", BrotliTransformKind.Identity, "\">"),
        new("", BrotliTransformKind.Identity, "\n"),
        new("", BrotliTransformKind.OmitLast3, ""),
        new("", BrotliTransformKind.Identity, "]"),
        new("", BrotliTransformKind.Identity, " for "),
        new("", BrotliTransformKind.OmitFirst3, ""),
        new("", BrotliTransformKind.OmitLast2, ""),
        new("", BrotliTransformKind.Identity, " a "),
        new("", BrotliTransformKind.Identity, " that "),
        new(" ", BrotliTransformKind.FermentFirst, ""),
        new("", BrotliTransformKind.Identity, ". "),
        new(".", BrotliTransformKind.Identity, ""),
        new(" ", BrotliTransformKind.Identity, ", "),
        new("", BrotliTransformKind.OmitFirst4, ""),
        new("", BrotliTransformKind.Identity, " with "),
        new("", BrotliTransformKind.Identity, "'"),
        new("", BrotliTransformKind.Identity, " from "),
        new("", BrotliTransformKind.Identity, " by "),
        new("", BrotliTransformKind.OmitFirst5, ""),
        new("", BrotliTransformKind.OmitFirst6, ""),
        new(" the ", BrotliTransformKind.Identity, ""),
        new("", BrotliTransformKind.OmitLast4, ""),
        new("", BrotliTransformKind.Identity, ". The "),
        new("", BrotliTransformKind.FermentAll, ""),
        new("", BrotliTransformKind.Identity, " on "),
        new("", BrotliTransformKind.Identity, " as "),
        new("", BrotliTransformKind.Identity, " is "),
        new("", BrotliTransformKind.OmitLast7, ""),
        new("", BrotliTransformKind.OmitLast1, "ing "),
        new("", BrotliTransformKind.Identity, "\n\t"),
        new("", BrotliTransformKind.Identity, ":"),
        new(" ", BrotliTransformKind.Identity, ". "),
        new("", BrotliTransformKind.Identity, "ed "),
        new("", BrotliTransformKind.OmitFirst9, ""),
        new("", BrotliTransformKind.OmitFirst7, ""),
        new("", BrotliTransformKind.OmitLast6, ""),
        new("", BrotliTransformKind.Identity, "("),
        new("", BrotliTransformKind.FermentFirst, ", "),
        new("", BrotliTransformKind.OmitLast8, ""),
        new("", BrotliTransformKind.Identity, " at "),
        new("", BrotliTransformKind.Identity, "ly "),
        new(" the ", BrotliTransformKind.Identity, " of "),
        new("", BrotliTransformKind.OmitLast5, ""),
        new("", BrotliTransformKind.OmitLast9, ""),
        new(" ", BrotliTransformKind.FermentFirst, ", "),
        new("", BrotliTransformKind.FermentFirst, "\""),
        new(".", BrotliTransformKind.Identity, "("),
        new("", BrotliTransformKind.FermentAll, " "),
        new("", BrotliTransformKind.FermentFirst, "\">"),
        new("", BrotliTransformKind.Identity, "=\""),
        new(" ", BrotliTransformKind.Identity, "."),
        new(".com/", BrotliTransformKind.Identity, ""),
        new(" the ", BrotliTransformKind.Identity, " of the "),
        new("", BrotliTransformKind.FermentFirst, "'"),
        new("", BrotliTransformKind.Identity, ". This "),
        new("", BrotliTransformKind.Identity, ","),
        new(".", BrotliTransformKind.Identity, " "),
        new("", BrotliTransformKind.FermentFirst, "("),
        new("", BrotliTransformKind.FermentFirst, "."),
        new("", BrotliTransformKind.Identity, " not "),
        new(" ", BrotliTransformKind.Identity, "=\""),
        new("", BrotliTransformKind.Identity, "er "),
        new(" ", BrotliTransformKind.FermentAll, " "),
        new("", BrotliTransformKind.Identity, "al "),
        new(" ", BrotliTransformKind.FermentAll, ""),
        new("", BrotliTransformKind.Identity, "='"),
        new("", BrotliTransformKind.FermentAll, "\""),
        new("", BrotliTransformKind.FermentFirst, ". "),
        new(" ", BrotliTransformKind.Identity, "("),
        new("", BrotliTransformKind.Identity, "ful "),
        new(" ", BrotliTransformKind.FermentFirst, ". "),
        new("", BrotliTransformKind.Identity, "ive "),
        new("", BrotliTransformKind.Identity, "less "),
        new("", BrotliTransformKind.FermentAll, "'"),
        new("", BrotliTransformKind.Identity, "est "),
        new(" ", BrotliTransformKind.FermentFirst, "."),
        new("", BrotliTransformKind.FermentAll, "\">"),
        new(" ", BrotliTransformKind.Identity, "='"),
        new("", BrotliTransformKind.FermentFirst, ","),
        new("", BrotliTransformKind.Identity, "ize "),
        new("", BrotliTransformKind.FermentAll, "."),
        new("Â ", BrotliTransformKind.Identity, ""),
        new(" ", BrotliTransformKind.Identity, ","),
        new("", BrotliTransformKind.FermentFirst, "=\""),
        new("", BrotliTransformKind.FermentAll, "=\""),
        new("", BrotliTransformKind.Identity, "ous "),
        new("", BrotliTransformKind.FermentAll, ", "),
        new("", BrotliTransformKind.FermentFirst, "='"),
        new(" ", BrotliTransformKind.FermentFirst, ","),
        new(" ", BrotliTransformKind.FermentAll, "=\""),
        new(" ", BrotliTransformKind.FermentAll, ", "),
        new("", BrotliTransformKind.FermentAll, ","),
        new("", BrotliTransformKind.FermentAll, "("),
        new("", BrotliTransformKind.FermentAll, ". "),
        new(" ", BrotliTransformKind.FermentAll, "."),
        new("", BrotliTransformKind.FermentAll, "='"),
        new(" ", BrotliTransformKind.FermentAll, ". "),
        new(" ", BrotliTransformKind.FermentFirst, "=\""),
        new(" ", BrotliTransformKind.FermentAll, "='"),
        new(" ", BrotliTransformKind.FermentFirst, "='"),
    ];

    /// <summary>Writes word <paramref name="wordId"/> of <paramref name="length"/>, transformed; -1 for no such word.</summary>
    public static int Write(int length, int wordId, Span<byte> destination)
    {
        if (length is < 4 or > 24)
        {
            return -1;
        }

        var bits = BitDepths[length];
        var transform = wordId >> bits;
        if (transform >= Transforms.Length)
        {
            return -1;
        }

        var index = wordId & ((1 << bits) - 1);
        return Transforms[transform].Apply(Words.AsSpan(_offsets[length] + index * length, length), destination);
    }

    private static int[] OffsetsOf()
    {
        var offsets = new int[25];
        for (var length = 4; length < 24; length++)
        {
            offsets[length + 1] = offsets[length] + length * (1 << BitDepths[length]);
        }

        return offsets;
    }

    private static byte[] Load()
    {
        using var stream = typeof(BrotliDictionary).Assembly.GetManifestResourceStream(
            "Adamantium.Core.Compression.BrotliDictionary.bin") ?? throw new InvalidOperationException(
            "Brotli's dictionary is missing from Adamantium.Core.");
        var words = new byte[stream.Length];
        stream.ReadExactly(words);
        return words;
    }
}
