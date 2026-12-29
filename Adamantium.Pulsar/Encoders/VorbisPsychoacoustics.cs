namespace Adamantium.Pulsar.Encoders;

/// <summary>What noise one channel's block hides, as energy, by bands a fraction of a bark wide: each band's masking
/// threshold, never below the threshold in quiet nor above a few times what it hid in the channel's block before of the
/// same size. A full-scale sine's lines have an energy of 1 here as in MP3, so the same model serves.</summary>
internal sealed class VorbisPsychoacoustics
{
    private readonly MaskingBands _bands;
    private readonly int[] _lineOf;
    private readonly float _rise;
    private readonly float[][] _previous;

    /// <param name="lines">Of a block.</param>
    /// <param name="lineWidth">Of a line, in hertz.</param>
    /// <param name="barks">The width of a band.</param>
    /// <param name="rise">How many times what a band hid in the block before it may hide now.</param>
    /// <param name="channels">Each remembered on its own.</param>
    public VorbisPsychoacoustics(int lines, double lineWidth, double barks, float rise, int channels)
    {
        var bounds = new List<int> { 0 };
        var next = barks;
        for (var line = 1; line < lines; line++)
        {
            if (MaskingBands.BarkOf(line * lineWidth) >= next)
            {
                bounds.Add(line);
                while (MaskingBands.BarkOf(line * lineWidth) >= next)
                {
                    next += barks;
                }
            }
        }

        bounds.Add(lines);
        Bounds = [.. bounds];
        _bands = new MaskingBands(Bounds, lineWidth, MaskingBands.TonalityLines);
        _lineOf = [.. Enumerable.Range(0, lines)];
        _rise = rise;
        _previous = [.. Enumerable.Range(0, channels).Select(_ => Enumerable.Repeat(float.MaxValue, _bands.Count).ToArray())];
    }

    public int Count => _bands.Count;

    public int[] Bounds { get; }

    /// <summary>The channel's noise each band hides, no more than the rise asked times what it hid in the block
    /// before, so noise does not run ahead of a sound that swells within the block.</summary>
    public void Analyze(ReadOnlySpan<float> lines, Span<float> allowed, int channel)
    {
        var previous = _previous[channel];
        _bands.Threshold(lines, _lineOf, allowed);
        for (var band = 0; band < _bands.Count; band++)
        {
            var threshold = Math.Min(allowed[band], _rise * previous[band]);
            previous[band] = threshold;
            allowed[band] = Math.Max(threshold, _bands.QuietOf(band));
        }
    }

    /// <summary>The channel's block before was of the other size: its noise is not compared with.</summary>
    public void Forget(int channel) => Array.Fill(_previous[channel], float.MaxValue);
}
