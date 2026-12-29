namespace Adamantium.Pulsar.Encoders;

/// <summary>Bits into bytes the highest first, as MPEG audio has them.</summary>
internal sealed class Mp3BitWriter(int capacity)
{
    private readonly byte[] _bytes = new byte[capacity];

    public int Position { get; private set; }

    public ReadOnlySpan<byte> Bytes => _bytes.AsSpan(0, (Position + 7) >> 3);

    public void Clear()
    {
        Array.Clear(_bytes, 0, (Position + 7) >> 3);
        Position = 0;
    }

    /// <summary>The lowest <paramref name="length"/> bits of <paramref name="value"/>, up to 32.</summary>
    public void Write(uint value, int length)
    {
        while (length > 0)
        {
            var free = 8 - (Position & 7);
            var taken = Math.Min(free, length);
            length -= taken;
            var bits = (value >> length) & ((1u << taken) - 1);
            _bytes[Position >> 3] |= (byte)(bits << (free - taken));
            Position += taken;
        }
    }

    public void Write(int value, int length) => Write((uint)value, length);

    public void WriteBit(bool value) => Write(value ? 1u : 0u, 1);
}
