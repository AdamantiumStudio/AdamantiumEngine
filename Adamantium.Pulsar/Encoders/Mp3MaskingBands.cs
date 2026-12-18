namespace Adamantium.Pulsar.Encoders;

/// <summary>The bands of one transform's lines as masking reckons them: where each sits on the bark scale, what of it is
/// heard in quiet - Terhardt's threshold, a full-scale sine being 96 dB and its lines' energy 1 - and how much each
/// band's energy hides in every other, by Schroeder's spreading, made so flat noise hides as much as it has. A band's
/// energy hides less the more tonal it is: by its spectral flatness, from 5.5 dB below it for noise to 14.5 dB and its
/// bark below for a tone.</summary>
internal sealed class Mp3MaskingBands
{
    private const double FullScaleLevel = 96;
    private const float Tiny = 1e-20f;

    private readonly int[] _bounds;
    private readonly float[] _bark;
    private readonly float[] _quiet;
    private readonly float[] _spreading;
    private readonly float[] _energy;
    private readonly float[] _offset;

    public Mp3MaskingBands(int[] bounds, double lineWidth)
    {
        _bounds = bounds;
        Count = bounds.Length - 1;
        _bark = new float[Count];
        _quiet = new float[Count];
        _spreading = new float[Count * Count];
        _energy = new float[Count];
        _offset = new float[Count];
        for (var band = 0; band < Count; band++)
        {
            _bark[band] = (float)BarkOf((bounds[band] + bounds[band + 1]) / 2.0 * lineWidth);
            var quiet = double.MaxValue;
            for (var line = bounds[band]; line < bounds[band + 1]; line++)
            {
                quiet = Math.Min(quiet, QuietOf((line + 0.5) * lineWidth));
            }

            _quiet[band] = (float)Math.Pow(10, (quiet - FullScaleLevel) / 10);
        }

        for (var band = 0; band < Count; band++)
        {
            var spread = 0.0;
            for (var masker = 0; masker < Count; masker++)
            {
                var value = Math.Pow(10, SpreadingOf(_bark[band] - _bark[masker]) / 10);
                _spreading[band * Count + masker] = (float)value;
                spread += value * WidthOf(masker);
            }

            var norm = WidthOf(band) / spread;
            for (var masker = 0; masker < Count; masker++)
            {
                _spreading[band * Count + masker] *= (float)norm;
            }
        }
    }

    public int Count { get; }

    public float QuietOf(int band) => _quiet[band];

    /// <summary>Each band's noise energy that is not heard, the bands' lines read through <paramref name="lineOf"/>.</summary>
    public void Threshold(ReadOnlySpan<float> lines, int[] lineOf, Span<float> thresholds)
    {
        for (var band = 0; band < Count; band++)
        {
            var energy = 0f;
            var logs = 0f;
            var width = WidthOf(band);
            for (var line = _bounds[band]; line < _bounds[band + 1]; line++)
            {
                var value = lines[lineOf[line]];
                var power = value * value + Tiny;
                energy += power;
                logs += MathF.Log(power);
            }

            _energy[band] = energy;
            // Spectral flatness in decibels: 0 for noise, -60 for a pure tone.
            var flatness = 10 / MathF.Log(10) * (logs / width - MathF.Log(energy / width));
            var tonality = Math.Clamp(flatness / -60, 0, 1);
            _offset[band] = MathF.Pow(10, -(tonality * (14.5f + _bark[band]) + (1 - tonality) * 5.5f) / 10);
        }

        for (var band = 0; band < Count; band++)
        {
            var threshold = 0f;
            for (var masker = 0; masker < Count; masker++)
            {
                threshold += _energy[masker] * _offset[masker] * _spreading[band * Count + masker];
            }

            thresholds[band] = threshold;
        }
    }

    private static double BarkOf(double frequency) =>
        13 * Math.Atan(0.00076 * frequency) + 3.5 * Math.Atan(Math.Pow(frequency / 7500, 2));

    private static double QuietOf(double frequency)
    {
        var kilohertz = Math.Max(frequency, 20) / 1000;
        return 3.64 * Math.Pow(kilohertz, -0.8) - 6.5 * Math.Exp(-0.6 * Math.Pow(kilohertz - 3.3, 2)) +
            0.001 * Math.Pow(kilohertz, 4);
    }

    private static double SpreadingOf(double barks) =>
        15.81 + 7.5 * (barks + 0.474) - 17.5 * Math.Sqrt(1 + (barks + 0.474) * (barks + 0.474));

    private float WidthOf(int band) => _bounds[band + 1] - _bounds[band];
}
