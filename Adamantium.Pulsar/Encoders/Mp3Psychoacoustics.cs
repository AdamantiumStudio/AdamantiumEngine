using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>What noise one channel's granule hides, band by band, from its own lines: each band's energy spread over the
/// bark scale by Schroeder's function, lowered by how tonal the band is - a tone hides less than noise does - never
/// below Terhardt's threshold of hearing nor far above the granule before's, so noise does not run ahead of a sound.
/// </summary>
internal sealed class Mp3Psychoacoustics
{
    /// <summary>The energy of a full-scale sine's lines in a granule.</summary>
    public const double FullScale = 1;

    private const int Bands = 22;
    private const double FullScaleLevel = 96;
    private const float Tiny = 1e-20f;
    private const float Rise = 8;

    private readonly Mp3Bands _bands;
    private readonly float[] _bark = new float[Bands];
    private readonly float[] _quiet = new float[Bands];
    private readonly float[] _spreading = new float[Bands * Bands];
    private readonly float[] _energy = new float[Bands];
    private readonly float[] _offset = new float[Bands];
    private readonly float[] _previous = new float[Bands];

    public Mp3Psychoacoustics(int sampleRate, Mp3Bands bands)
    {
        _bands = bands;
        var lineWidth = sampleRate / 2.0 / Mp3QuantizedGranule.Lines;
        for (var band = 0; band < Bands; band++)
        {
            var from = bands.Long[band];
            var to = bands.Long[band + 1];
            _bark[band] = (float)BarkOf((from + to) / 2.0 * lineWidth);
            var quiet = double.MaxValue;
            for (var line = from; line < to; line++)
            {
                quiet = Math.Min(quiet, QuietOf((line + 0.5) * lineWidth));
            }

            _quiet[band] = (float)(FullScale * Math.Pow(10, (quiet - FullScaleLevel) / 10));
        }

        for (var band = 0; band < Bands; band++)
        {
            var spread = 0.0;
            for (var masker = 0; masker < Bands; masker++)
            {
                var value = Math.Pow(10, SpreadingOf(_bark[band] - _bark[masker]) / 10);
                _spreading[band * Bands + masker] = (float)value;
                spread += value * WidthOf(masker);
            }

            // Flat noise is to hide as much as it has, however narrow the bands around it are.
            var norm = WidthOf(band) / spread;
            for (var masker = 0; masker < Bands; masker++)
            {
                _spreading[band * Bands + masker] *= (float)norm;
            }
        }

        Array.Fill(_previous, float.MaxValue);
    }

    /// <summary>Each band's noise energy that is not heard; what the granule is to cost, as perceptual entropy.</summary>
    public float Analyze(ReadOnlySpan<float> lines, Span<float> allowed)
    {
        for (var band = 0; band < Bands; band++)
        {
            var from = _bands.Long[band];
            var to = _bands.Long[band + 1];
            var energy = 0f;
            var logs = 0f;
            for (var line = from; line < to; line++)
            {
                var power = lines[line] * lines[line] + Tiny;
                energy += power;
                logs += MathF.Log(power);
            }

            _energy[band] = energy;
            var width = to - from;
            // Spectral flatness in decibels: 0 for noise, -60 for a pure tone.
            var flatness = 10 / MathF.Log(10) * (logs / width - MathF.Log(energy / width));
            var tonality = Math.Clamp(flatness / -60, 0, 1);
            _offset[band] = MathF.Pow(10, -(tonality * (14.5f + _bark[band]) + (1 - tonality) * 5.5f) / 10);
        }

        var entropy = 0f;
        for (var band = 0; band < Bands; band++)
        {
            var threshold = 0f;
            for (var masker = 0; masker < Bands; masker++)
            {
                threshold += _energy[masker] * _offset[masker] * _spreading[band * Bands + masker];
            }

            threshold = Math.Max(Math.Min(threshold, Rise * _previous[band]), _quiet[band]);
            _previous[band] = threshold;
            allowed[band] = threshold;
            entropy += WidthOf(band) * MathF.Log2(1 + _energy[band] / threshold) / 2;
        }

        return entropy;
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

    private float WidthOf(int band) => _bands.Long[band + 1] - _bands.Long[band];
}
