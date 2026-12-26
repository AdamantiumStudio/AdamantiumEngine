using System.Diagnostics;

namespace Adamantium.Pulsar.Outputs;

/// <summary>What an output measures from its start: written by whatever fills it, read by any.</summary>
internal sealed class OutputMeter(AudioFormat format)
{
    private long _framesRendered;
    private long _gaps;
    private long _longestBetweenFills;
    private long _longestRender;
    private long _lastFill;

    public AudioOutputStatistics Statistics => new(Volatile.Read(ref _framesRendered), Volatile.Read(ref _gaps),
        Stopwatch.GetElapsedTime(0, Volatile.Read(ref _longestBetweenFills)),
        Stopwatch.GetElapsedTime(0, Volatile.Read(ref _longestRender)));

    public void Render(IAudioRenderer renderer, Span<float> samples)
    {
        var before = Stopwatch.GetTimestamp();
        renderer.Render(samples, format);
        var after = Stopwatch.GetTimestamp();
        Raise(ref _longestRender, after - before);
        Volatile.Write(ref _framesRendered, _framesRendered + samples.Length / format.Channels);
    }

    /// <summary>The device was given more; <paramref name="ranDry"/> where it had played all it had.</summary>
    public void Filled(bool ranDry)
    {
        var now = Stopwatch.GetTimestamp();
        if (_lastFill != 0)
        {
            Raise(ref _longestBetweenFills, now - _lastFill);
            if (ranDry)
            {
                Volatile.Write(ref _gaps, _gaps + 1);
            }
        }

        _lastFill = now;
    }

    /// <summary>What passes between two devices is no time between two fills of one.</summary>
    public void ForgetLastFill() => _lastFill = 0;

    private static void Raise(ref long longest, long value)
    {
        if (value > longest)
        {
            Volatile.Write(ref longest, value);
        }
    }
}
