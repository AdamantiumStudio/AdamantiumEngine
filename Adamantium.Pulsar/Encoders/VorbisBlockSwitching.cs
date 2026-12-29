namespace Adamantium.Pulsar.Encoders;

/// <summary>Where a block of 2048 is to be eight of 256: where it holds a sharp start, whose noise a long block would
/// spread ahead of it. Sound is taken by segments of 128 samples, each segment's energy that of all channels'
/// differences from the sample before; a start is a segment of more than ten times the most of the four before it,
/// and not near silence. Long block p is centered at p times 1024; the eight short ones that stand for it reach from
/// 576 before its center to 576 after, and it is short where a start is in that reach.</summary>
internal sealed class VorbisBlockSwitching(int channels)
{
    private const int Segment = 128;
    private const int Ring = 32;
    private const int Before = 4;
    private const float Ratio = 10;
    private const float Quiet = 1e-5f;

    private readonly float[] _energy = new float[Ring];
    private readonly float[] _last = new float[channels];
    private long _segments;

    /// <summary>Takes the next <paramref name="count"/> samples of each channel, from <paramref name="from"/>.
    /// </summary>
    public void Add(float[][] samples, int from, int count)
    {
        for (var start = from; start < from + count; start += Segment)
        {
            var energy = 0f;
            for (var channel = 0; channel < channels; channel++)
            {
                var source = samples[channel];
                var last = _last[channel];
                for (var at = start; at < start + Segment; at++)
                {
                    var difference = source[at] - last;
                    energy += difference * difference;
                    last = source[at];
                }

                _last[channel] = last;
            }

            _energy[_segments++ % Ring] = energy;
        }
    }

    /// <summary>Whether long block <paramref name="block"/>, all of whose reach has been taken, is to be short.
    /// </summary>
    public bool IsShort(long block)
    {
        var first = Math.Max(Before, 8 * block - 5);
        for (var segment = first; segment <= 8 * block + 4; segment++)
        {
            var most = 0f;
            for (var back = 1; back <= Before; back++)
            {
                most = Math.Max(most, _energy[(segment - back) % Ring]);
            }

            var energy = _energy[segment % Ring];
            if (energy > Quiet && energy > Ratio * most)
            {
                return true;
            }
        }

        return false;
    }
}
