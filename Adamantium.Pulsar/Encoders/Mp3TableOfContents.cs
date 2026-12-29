namespace Adamantium.Pulsar.Encoders;

/// <summary>Where in the file each hundredth of the sound begins, for a player to seek by: the byte each frame begins at,
/// sampled every so many frames - twice as far apart each time the samples fill up - and read out as 100 bytes, each a
/// 256th of the file.</summary>
internal sealed class Mp3TableOfContents
{
    private const int Samples = 256;

    private readonly long[] _frame = new long[Samples];
    private readonly long[] _offset = new long[Samples];
    private int _count;
    private long _every = 1;

    /// <summary>The frame of that index begins that many bytes after the first frame of sound.</summary>
    public void Add(long frame, long offset)
    {
        if (frame % _every != 0)
        {
            return;
        }

        if (_count == Samples)
        {
            for (var index = 0; index < Samples / 2; index++)
            {
                _frame[index] = _frame[2 * index];
                _offset[index] = _offset[2 * index];
            }

            _count = Samples / 2;
            _every *= 2;
            if (frame % _every != 0)
            {
                return;
            }
        }

        _frame[_count] = frame;
        _offset[_count++] = offset;
    }

    public void WriteTo(Span<byte> table, long frames, long bytes)
    {
        var sample = 0;
        for (var hundredth = 0; hundredth < table.Length; hundredth++)
        {
            var frame = (double)frames * hundredth / table.Length;
            while (sample + 1 < _count && _frame[sample + 1] <= frame)
            {
                sample++;
            }

            var offset = (double)_offset[sample];
            if (sample + 1 < _count)
            {
                var part = (frame - _frame[sample]) / (_frame[sample + 1] - _frame[sample]);
                offset += part * (_offset[sample + 1] - _offset[sample]);
            }

            table[hundredth] = (byte)Math.Min(255, bytes > 0 ? 256 * offset / bytes : 0);
        }
    }
}
