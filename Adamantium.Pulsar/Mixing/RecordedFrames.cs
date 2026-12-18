namespace Adamantium.Pulsar.Mixing;

/// <summary>The stereo frames of a bus as they are heard, after its volume, on their way to a recording: written on the
/// output's thread, read on the recording's, without a lock. What finds it full is left out and counted.</summary>
internal sealed class RecordedFrames
{
    /// <summary>Two seconds at 48 kHz.</summary>
    public const int Capacity = 96000;

    private const int Channels = 2;

    private readonly float[] _frames = new float[Channels * Capacity];
    private long _written;
    private long _read;
    private long _dropped;

    public long Written => Volatile.Read(ref _written);

    public long Dropped => Volatile.Read(ref _dropped);

    /// <summary>On the output's thread: a block of <paramref name="samples"/> turned from one gain to another, as the
    /// mixer turns it; none for silence.</summary>
    public void Write(ReadOnlySpan<float> samples, int frames, float from, float to)
    {
        if (_written + frames - Volatile.Read(ref _read) > Capacity)
        {
            Volatile.Write(ref _dropped, _dropped + frames);
            return;
        }

        var step = (to - from) / frames;
        var gain = from;
        for (var frame = 0; frame < frames; frame++)
        {
            gain = from == to ? to : gain + step;
            var at = (int)((_written + frame) % Capacity) * Channels;
            if (samples.IsEmpty || gain == 0)
            {
                _frames[at] = 0;
                _frames[at + 1] = 0;
            }
            else
            {
                _frames[at] = samples[frame * Channels] * gain;
                _frames[at + 1] = samples[frame * Channels + 1] * gain;
            }
        }

        Volatile.Write(ref _written, _written + frames);
    }

    /// <summary>On the recording's thread: the next frames, up to frame <paramref name="end"/>, as many as
    /// <paramref name="samples"/> holds; how many there were.</summary>
    public int Read(Span<float> samples, long end)
    {
        var count = (int)Math.Min(Math.Min(Written, end) - _read, samples.Length / Channels);
        if (count <= 0)
        {
            return 0;
        }

        var from = (int)(_read % Capacity);
        var first = Math.Min(count, Capacity - from);
        _frames.AsSpan(Channels * from, Channels * first).CopyTo(samples);
        _frames.AsSpan(0, Channels * (count - first)).CopyTo(samples[(Channels * first)..]);
        Volatile.Write(ref _read, _read + count);
        return count;
    }
}
