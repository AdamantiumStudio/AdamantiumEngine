namespace Adamantium.Pulsar.Decoding;

/// <summary>A stream read only forward - a station's, as it comes - with what is ahead seen before it is taken: a
/// decoder finds its frames in it without seeking, and without waiting. What did not come yet is said
/// (<see cref="IsShort"/>), and <see cref="FillAsync"/> waits for it.</summary>
internal sealed class ForwardReader(Stream stream) : IDisposable
{
    /// <summary>As many bytes a sound's beginning may take - its headers, and the pictures of an album among them -
    /// before it is no beginning.</summary>
    public const int LongestBeginning = 1 << 24;

    private const int FirstCapacity = 1 << 16;
    private const int LongestSearch = 1 << 16;

    private byte[] _buffer = new byte[FirstCapacity];
    private int _start;
    private int _end;
    private int _mark = -1;
    private int _passed;

    /// <summary>The bytes come to, not taken yet.</summary>
    public int Available => _end - _start;

    /// <summary>No more bytes come than those ahead.</summary>
    public bool HasEnded { get; private set; }

    /// <summary>The bytes asked for last did not come yet, though they may: more is to be waited for.</summary>
    public bool IsShort { get; private set; }

    /// <summary>The bytes taken since <see cref="Mark"/>, and those ahead.</summary>
    public int Marked => _end - _mark;

    /// <summary>Whether <paramref name="count"/> bytes are ahead; false where the stream ended before them, or they did
    /// not come yet (<see cref="IsShort"/>).</summary>
    public bool Has(int count)
    {
        var has = Available >= count;
        IsShort = !has && !HasEnded;
        return has;
    }

    /// <summary>The bytes ahead, as many as <see cref="Has"/> found; not taken.</summary>
    public ReadOnlySpan<byte> Ahead(int count) => _buffer.AsSpan(_start, Math.Min(count, Available));

    /// <summary>Takes <paramref name="count"/> bytes, of those ahead.</summary>
    public void Take(int count)
    {
        _start += Math.Min(count, Available);
        _passed = 0;
    }

    /// <summary>Takes a byte that begins nothing known; false once as many in a row were taken as are looked through.
    /// </summary>
    public bool TryPass()
    {
        if (_passed > LongestSearch)
        {
            return false;
        }

        _start++;
        _passed++;
        return true;
    }

    /// <summary>Takes <paramref name="count"/> bytes, as many as came of them; false where that is fewer.</summary>
    public bool Skip(long count)
    {
        while (count > 0)
        {
            if (!Has(1))
            {
                return false;
            }

            var taken = (int)Math.Min(count, Available);
            Take(taken);
            count -= taken;
        }

        return true;
    }

    /// <summary>What is taken from here on can be given back by <see cref="Rewind"/>, until
    /// <see cref="Unmark"/>.</summary>
    public void Mark() => _mark = _start;

    /// <summary>Gives back what was taken since <see cref="Mark"/>.</summary>
    public void Rewind()
    {
        _start = _mark;
        _passed = 0;
    }

    public void Unmark() => _mark = -1;

    /// <summary>Waits for more bytes, as many as come at once, or for the stream's end.</summary>
    public async ValueTask FillAsync(CancellationToken cancellation)
    {
        if (_end == _buffer.Length)
        {
            MakeRoom();
        }

        var read = await stream.ReadAsync(_buffer.AsMemory(_end), cancellation).ConfigureAwait(false);
        HasEnded = read == 0;
        _end += read;
    }

    public void Dispose() => stream.Dispose();

    private void MakeRoom()
    {
        // Taken bytes give their room, but for those marked; where they give little, the buffer grows.
        var first = _mark >= 0 ? _mark : _start;
        var held = _end - first;
        var buffer = held > _buffer.Length / 2 ? new byte[_buffer.Length * 2] : _buffer;
        _buffer.AsSpan(first, held).CopyTo(buffer);
        _buffer = buffer;
        _start -= first;
        _end = held;
        _mark = _mark >= 0 ? 0 : -1;
    }
}
