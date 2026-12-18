using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>What noise one channel's granule hides, band by band, from its own lines: a long block's by its 22 bands, a
/// short block's by the 13 of each window. Never below the threshold in quiet, and a long block's never far above the
/// granule before's, so noise does not run ahead of a sound.</summary>
internal sealed class Mp3Psychoacoustics
{
    private const int LongBands = 22;
    private const int ShortBands = 13;
    private const float Rise = 8;
    private const float ShortRise = 2;

    private readonly MaskingBands _long;
    private readonly MaskingBands _short;
    private readonly int[] _longLines = [.. Enumerable.Range(0, Mp3QuantizedGranule.Lines)];
    private readonly int[][] _shortLines = new int[3][];
    private readonly float[] _thresholds = new float[LongBands];
    private readonly float[] _previous = new float[LongBands];
    private readonly float[] _previousShort = new float[ShortBands];

    public Mp3Psychoacoustics(int sampleRate, Mp3Bands bands)
    {
        _long = new MaskingBands(bands.Long, sampleRate / 2.0 / Mp3QuantizedGranule.Lines, MaskingBands.TonalityLines);
        _short = new MaskingBands(bands.Short, sampleRate / 2.0 / (Mp3QuantizedGranule.Lines / 3));
        for (var window = 0; window < 3; window++)
        {
            var lines = _shortLines[window] = new int[Mp3QuantizedGranule.Lines / 3];
            for (var band = 0; band < ShortBands; band++)
            {
                var width = bands.Short[band + 1] - bands.Short[band];
                for (var at = 0; at < width; at++)
                {
                    lines[bands.Short[band] + at] = bands.Short[band] * 3 + window * width + at;
                }
            }
        }

        Array.Fill(_previous, float.MaxValue);
    }

    /// <summary>Each band's noise energy that is not heard; what the granule is to cost, as perceptual entropy.</summary>
    public float Analyze(ReadOnlySpan<float> lines, Mp3Layout layout, Span<float> allowed)
    {
        if (layout.IsShort)
        {
            for (var window = 0; window < 3; window++)
            {
                _short.Threshold(lines, _shortLines[window], _thresholds);
                for (var band = 0; band < ShortBands; band++)
                {
                    var threshold = Math.Min(_thresholds[band], ShortRise * _previousShort[band]);
                    _previousShort[band] = threshold;
                    allowed[band * 3 + window] = Math.Max(threshold, _short.QuietOf(band));
                }
            }

            Array.Fill(_previous, float.MaxValue);
            return EntropyOf(lines, layout, allowed);
        }

        Array.Fill(_previousShort, float.MaxValue);
        _long.Threshold(lines, _longLines, _thresholds);
        for (var band = 0; band < LongBands; band++)
        {
            var threshold = Math.Max(Math.Min(_thresholds[band], Rise * _previous[band]), _long.QuietOf(band));
            _previous[band] = threshold;
            allowed[band] = threshold;
        }

        return EntropyOf(lines, layout, allowed);
    }

    /// <summary>The perceptual entropy of lines whose bands' allowed noise is known: about the bits they cost.</summary>
    public static float EntropyOf(ReadOnlySpan<float> lines, Mp3Layout layout, ReadOnlySpan<float> allowed)
    {
        var entropy = 0f;
        for (var band = 0; band < layout.Bands; band++)
        {
            var energy = 0f;
            for (var line = layout.Bounds[band]; line < layout.Bounds[band + 1]; line++)
            {
                energy += lines[line] * lines[line];
            }

            entropy += (layout.Bounds[band + 1] - layout.Bounds[band]) * MathF.Log2(1 + energy / allowed[band]) / 2;
        }

        return entropy;
    }
}
