namespace Adamantium.Core.Compression;

/// <summary>The blocks of one category of a Brotli meta-block - literals, commands or distances (RFC 7932 6).</summary>
internal struct BrotliBlockCategory
{
    public int Types;
    public PrefixCode TypeCode;
    public PrefixCode CountCode;
    public int Type;
    public int Previous;
    public int Remaining;
}
