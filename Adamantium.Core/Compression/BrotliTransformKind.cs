namespace Adamantium.Core.Compression;

/// <summary>What a Brotli word transform does to the dictionary word between its prefix and suffix (RFC 7932 8).</summary>
internal enum BrotliTransformKind : byte
{
    Identity,
    FermentFirst,
    FermentAll,
    OmitFirst1,
    OmitFirst2,
    OmitFirst3,
    OmitFirst4,
    OmitFirst5,
    OmitFirst6,
    OmitFirst7,
    OmitFirst8,
    OmitFirst9,
    OmitLast1,
    OmitLast2,
    OmitLast3,
    OmitLast4,
    OmitLast5,
    OmitLast6,
    OmitLast7,
    OmitLast8,
    OmitLast9,
}
