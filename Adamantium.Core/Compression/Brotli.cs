using System;
using System.IO;

namespace Adamantium.Core.Compression;

/// <summary>Brotli (RFC 7932), as WOFF2 and HTTP store it, decoded in C# the same on every platform.</summary>
public static class Brotli
{
    /// <summary>What <paramref name="input"/> unpacks to; <see cref="InvalidDataException"/> where it is not Brotli.</summary>
    /// <param name="input">One whole Brotli stream; bytes after its end are not read.</param>
    /// <param name="maximumLength">The most bytes it may unpack to; a stream that says it holds more is refused.</param>
    public static byte[] Decode(ReadOnlySpan<byte> input, int maximumLength = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);
        var decoder = new BrotliDecoder(input, maximumLength);
        return decoder.Decode();
    }
}
