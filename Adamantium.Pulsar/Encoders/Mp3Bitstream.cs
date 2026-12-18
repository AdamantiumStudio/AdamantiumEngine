namespace Adamantium.Pulsar.Encoders;

/// <summary>The frames of Layer III as they go to the stream, the bit reservoir between them: each frame's main data
/// begins in what the frames before left free of theirs, at most 511 bytes back, so a frame is written only once the
/// frames after have filled it; what is left free beyond that is stuffed with zeros.</summary>
internal sealed class Mp3Bitstream(Stream stream)
{
    /// <summary>The farthest back main data may begin, main_data_begin's 9 bits.</summary>
    public const int Farthest = 511;

    private const int Capacity = 1 << 13;
    private const int MostFrames = 32;

    private readonly byte[] _buffer = new byte[Capacity];
    private readonly int[] _slotStart = new int[MostFrames];
    private readonly int[] _slotEnd = new int[MostFrames];
    private int _slots;
    private int _slot;
    private int _length;
    private int _fill;

    public long Written { get; private set; }

    public int Free
    {
        get
        {
            var free = 0;
            for (var slot = _slot; slot < _slots; slot++)
            {
                free += _slotEnd[slot] - Math.Max(_slotStart[slot], _fill);
            }

            return free;
        }
    }

    /// <summary>Begins a frame by its header, stuffing what is free too far back; where its main data begins.</summary>
    public int Begin(ReadOnlySpan<byte> header, int sideInfoLength, int length)
    {
        var free = Free;
        while (free > Farthest)
        {
            var skipped = Math.Min(free - Farthest, _slotEnd[_slot] - _fill);
            _fill += skipped;
            free -= skipped;
            NextSlotWhereFull();
        }

        Flush();
        if (_slots == MostFrames || _length + length > Capacity)
        {
            throw new InvalidOperationException("The frames waiting for main data are too many.");
        }

        _buffer.AsSpan(_length, length).Clear();
        header.CopyTo(_buffer.AsSpan(_length));
        _slotStart[_slots] = _length + header.Length + sideInfoLength;
        _slotEnd[_slots] = _length + length;
        _slots++;
        _length += length;
        if (_slot == _slots - 1)
        {
            _fill = Math.Max(_fill, _slotStart[_slot]);
        }

        return free;
    }

    /// <summary>The side information of the frame begun last; before its main data is written.</summary>
    public void SetSideInfo(ReadOnlySpan<byte> sideInfo) =>
        sideInfo.CopyTo(_buffer.AsSpan(_slotStart[_slots - 1] - sideInfo.Length));

    /// <summary>Main data into the free bytes of the frames begun, the earliest first.</summary>
    public void Write(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            if (_slot == _slots)
            {
                throw new InvalidOperationException("The main data is more than the frames hold.");
            }

            var taken = Math.Min(bytes.Length, _slotEnd[_slot] - _fill);
            bytes[..taken].CopyTo(_buffer.AsSpan(_fill));
            _fill += taken;
            bytes = bytes[taken..];
            NextSlotWhereFull();
        }

        Flush();
    }

    /// <summary>Writes every frame, what is free in them left zero.</summary>
    public void Finish()
    {
        _fill = _length;
        _slot = _slots;
        Flush();
    }

    private void NextSlotWhereFull()
    {
        while (_slot < _slots && _fill >= _slotEnd[_slot])
        {
            _slot++;
            if (_slot < _slots)
            {
                _fill = Math.Max(_fill, _slotStart[_slot]);
            }
        }
    }

    private void Flush()
    {
        var done = _slot < _slots ? _fill : _length;
        if (done == 0)
        {
            return;
        }

        stream.Write(_buffer, 0, done);
        Written += done;
        _buffer.AsSpan(done, _length - done).CopyTo(_buffer);
        _length -= done;
        _fill -= done;
        var count = 0;
        for (var slot = _slot; slot < _slots; slot++, count++)
        {
            _slotStart[count] = Math.Max(_slotStart[slot] - done, 0);
            _slotEnd[count] = _slotEnd[slot] - done;
        }

        _slots = count;
        _slot = 0;
    }
}
