namespace Adamantium.Pulsar.Encoders;

/// <summary>The bits of a Vorbis packet as it is written, the lowest of each byte first (Vorbis I, 2); its length is
/// in bits.</summary>
internal sealed class VorbisBitWriter
{
    private byte[] _bytes = new byte[1 << 12];
    private int _position;

    public int Length => _position;

    public ReadOnlySpan<byte> Bytes => _bytes.AsSpan(0, (_position + 7) / 8);

    public void Clear()
    {
        Array.Clear(_bytes, 0, (_position + 7) / 8);
        _position = 0;
    }

    /// <summary>The lowest <paramref name="count"/> bits of the value, up to 32, the lowest first.</summary>
    public void Write(uint value, int count)
    {
        if ((_position + count + 7) / 8 >= _bytes.Length)
        {
            Array.Resize(ref _bytes, _bytes.Length * 2);
        }

        while (count > 0)
        {
            var bit = _position & 7;
            var taken = Math.Min(8 - bit, count);
            _bytes[_position >> 3] |= (byte)((value & ((1u << taken) - 1)) << bit);
            value >>= taken;
            count -= taken;
            _position += taken;
        }
    }

    public void WriteFlag(bool value) => Write(value ? 1u : 0u, 1);
}
