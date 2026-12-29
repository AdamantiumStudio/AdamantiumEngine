namespace Adamantium.Pulsar.Decoding;

/// <summary>An Ogg page's checksum, RFC 3533's: of the page with its checksum's field as zeros; polynomial 0x04C11DB7,
/// from 0, the highest bit first.</summary>
internal static class OggChecksum
{
    private static readonly uint[] Table = TableOf();

    public static uint Of(ReadOnlySpan<byte> page)
    {
        var sum = 0u;
        for (var index = 0; index < page.Length; index++)
        {
            var value = index is >= 22 and < 26 ? (byte)0 : page[index];
            sum = sum << 8 ^ Table[(sum >> 24 ^ value) & 0xFF];
        }

        return sum;
    }

    private static uint[] TableOf()
    {
        var table = new uint[256];
        for (var value = 0u; value < 256; value++)
        {
            var sum = value << 24;
            for (var bit = 0; bit < 8; bit++)
            {
                sum = (sum & 0x80000000) != 0 ? sum << 1 ^ 0x04C11DB7 : sum << 1;
            }

            table[value] = sum;
        }

        return table;
    }
}
