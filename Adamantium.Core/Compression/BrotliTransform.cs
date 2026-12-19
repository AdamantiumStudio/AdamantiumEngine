using System;
using System.Text;

namespace Adamantium.Core.Compression;

/// <summary>One of the 121 forms of a Brotli dictionary word: a prefix, the word changed by its kind, a suffix.</summary>
internal readonly struct BrotliTransform
{
    /// <summary>The longest word a transform makes: 24 bytes of a word and 13 added.</summary>
    public const int LongestWord = 37;

    /// <summary>The prefix and suffix one byte a character, as the specification's C strings are.</summary>
    public BrotliTransform(string prefix, BrotliTransformKind kind, string suffix)
    {
        Prefix = Encoding.Latin1.GetBytes(prefix);
        Kind = kind;
        Suffix = Encoding.Latin1.GetBytes(suffix);
    }

    public byte[] Prefix { get; }

    public BrotliTransformKind Kind { get; }

    public byte[] Suffix { get; }

    /// <summary>Writes <paramref name="word"/> transformed to <paramref name="destination"/>; returns its length.</summary>
    public int Apply(ReadOnlySpan<byte> word, Span<byte> destination)
    {
        Prefix.CopyTo(destination);
        var at = Prefix.Length;
        var start = 0;
        var count = word.Length;
        if (Kind is >= BrotliTransformKind.OmitFirst1 and <= BrotliTransformKind.OmitFirst9)
        {
            start = Math.Min(Kind - BrotliTransformKind.OmitFirst1 + 1, word.Length);
            count = word.Length - start;
        }
        else if (Kind >= BrotliTransformKind.OmitLast1)
        {
            count = Math.Max(0, word.Length - (Kind - BrotliTransformKind.OmitLast1 + 1));
        }

        var body = destination.Slice(at, count);
        word.Slice(start, count).CopyTo(body);
        if (Kind == BrotliTransformKind.FermentFirst && count > 0)
        {
            Ferment(body, 0);
        }
        else if (Kind == BrotliTransformKind.FermentAll)
        {
            for (var position = 0; position < count;)
            {
                position += Ferment(body, position);
            }
        }

        at += count;
        Suffix.CopyTo(destination[at..]);
        return at + Suffix.Length;
    }

    private static int Ferment(Span<byte> word, int position)
    {
        var lead = word[position];
        if (lead < 192)
        {
            if (lead is >= 97 and <= 122)
            {
                word[position] ^= 32;
            }

            return 1;
        }

        if (lead < 224)
        {
            if (position + 1 < word.Length)
            {
                word[position + 1] ^= 32;
            }

            return 2;
        }

        if (position + 2 < word.Length)
        {
            word[position + 2] ^= 5;
        }

        return 3;
    }
}
