using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>The loops of ISO/IEC 11172-3 annex C.1.5.4 for one channel of a granule: the inner finds the global gain
/// whose lines fit the bits, the outer amplifies the bands whose noise passes what can be heard, until none does or no
/// scalefactor is left to raise. The attempt whose noise passes the least is the one written.</summary>
internal sealed partial class Mp3Quantizer
{
    private const int Lines = Mp3QuantizedGranule.Lines;
    private const int Attempts = 40;
    private const float Rounding = 0.4054f;
    private const float Silent = 1e-7f;

    private readonly float[] _xr34 = new float[Lines];
    private readonly float[] _scaled = new float[Lines];
    private readonly int[] _values = new int[Lines];
    private readonly int[] _scalefactor = new int[Mp3QuantizedGranule.MostScalefactors];
    private readonly bool[] _amplified = new bool[Mp3QuantizedGranule.MostScalefactors];
    private Mp3Granule _info;
    private int _quadruplesEnd;

    /// <summary>The lines quantized in at most <paramref name="bits"/>, each band's noise under what is allowed.</summary>
    public void Quantize(ReadOnlySpan<float> lines, ReadOnlySpan<float> allowed, Mp3Layout layout, int blockType, int bits,
        Mp3QuantizedGranule granule)
    {
        lines.CopyTo(granule.Signs);
        var largest = 0f;
        for (var at = 0; at < Lines; at++)
        {
            var magnitude = MathF.Abs(lines[at]);
            _xr34[at] = MathF.Sqrt(magnitude * MathF.Sqrt(magnitude));
            largest = Math.Max(largest, magnitude);
        }

        if (largest < Silent)
        {
            granule.Silence(blockType);
            return;
        }

        _info = new Mp3Granule { WindowSwitching = blockType != 0, BlockType = blockType };
        Array.Clear(_scalefactor);
        var best = float.MaxValue;
        var found = false;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var compress = CompressOf(layout, _scalefactor);
            if (compress < 0)
            {
                break;
            }

            var part2 = layout.Part2Length(compress);
            Scale(layout);
            var gain = SearchGain(bits - part2, layout, out var spent);
            if (part2 + spent > bits)
            {
                break;
            }

            var over = OverNoise(lines, allowed, layout, gain, out var overBands);
            if (!found || over < best)
            {
                found = true;
                best = over;
                _values.CopyTo(granule.Values, 0);
                _scalefactor.CopyTo(granule.Scalefactor, 0);
                granule.Info = _info;
                granule.Info.GlobalGain = gain;
                granule.Info.ScalefacCompress = compress;
                granule.QuadruplesEnd = _quadruplesEnd;
                granule.Part2Length = part2;
            }

            if (overBands == 0 || !Amplify(layout))
            {
                break;
            }
        }

        if (!found)
        {
            granule.Silence(blockType);
            return;
        }

        var huffman = CountBits(granule.Values, layout, ref granule.Info, out var end, everyDivision: true);
        granule.QuadruplesEnd = end;
        granule.Info.Part23Length = granule.Part2Length + huffman;
    }

    private static float StepOf(int gain) => MathF.Pow(2, -0.1875f * (gain - 210));

    private static int CompressOf(Mp3Layout layout, int[] scalefactor)
    {
        var lower = 0;
        var upper = 0;
        for (var band = 0; band < layout.Scalefactors; band++)
        {
            if (band < layout.Lower)
            {
                lower = Math.Max(lower, scalefactor[band]);
            }
            else
            {
                upper = Math.Max(upper, scalefactor[band]);
            }
        }

        var best = -1;
        for (var compress = 0; compress < 16; compress++)
        {
            if (lower < 1 << Mp3Tables.Slen1[compress] && upper < 1 << Mp3Tables.Slen2[compress] &&
                (best < 0 || layout.Part2Length(compress) < layout.Part2Length(best)))
            {
                best = compress;
            }
        }

        return best;
    }

    private void Scale(Mp3Layout layout)
    {
        for (var band = 0; band < layout.Bands; band++)
        {
            var factor = band < layout.Scalefactors ? MathF.Pow(2, 0.375f * _scalefactor[band]) : 1;
            for (var at = layout.Bounds[band]; at < layout.Bounds[band + 1]; at++)
            {
                _scaled[at] = _xr34[at] * factor;
            }
        }
    }

    private int SearchGain(int bits, Mp3Layout layout, out int spent)
    {
        var largest = 0f;
        for (var at = 0; at < Lines; at++)
        {
            largest = Math.Max(largest, _scaled[at]);
        }

        var low = (int)Math.Floor(210 - Math.Log2((Mp3HuffmanCodes.Largest + 1 - Rounding) / largest) / 0.1875) + 1;
        low = Math.Clamp(low, 0, 255);
        while (low < 255 && largest * StepOf(low) + Rounding >= Mp3HuffmanCodes.Largest + 1)
        {
            low++;
        }

        var high = 255;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (QuantizeAt(middle, layout) <= bits)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        spent = QuantizeAt(low, layout);
        return low;
    }

    private int QuantizeAt(int gain, Mp3Layout layout)
    {
        var step = StepOf(gain);
        for (var at = 0; at < Lines; at++)
        {
            _values[at] = Math.Min((int)(_scaled[at] * step + Rounding), Mp3HuffmanCodes.Largest);
        }

        return CountBits(_values, layout, ref _info, out _quadruplesEnd, everyDivision: false);
    }

    private float OverNoise(ReadOnlySpan<float> lines, ReadOnlySpan<float> allowed, Mp3Layout layout, int gain,
        out int overBands)
    {
        overBands = 0;
        var over = 0f;
        for (var band = 0; band < layout.Bands; band++)
        {
            var scalefactor = band < layout.Scalefactors ? _scalefactor[band] : 0;
            var step = MathF.Pow(2, 0.25f * (gain - 210) - 0.5f * scalefactor);
            var noise = 0f;
            for (var at = layout.Bounds[band]; at < layout.Bounds[band + 1]; at++)
            {
                var error = MathF.Abs(lines[at]) - Mp3Tables.Power43(_values[at]) * step;
                noise += error * error;
            }

            var passes = noise > allowed[band];
            if (passes)
            {
                overBands++;
                over += 10 * MathF.Log10(noise / allowed[band]);
            }

            if (band < layout.Scalefactors)
            {
                _amplified[band] = passes;
            }
        }

        return over;
    }

    private bool Amplify(Mp3Layout layout)
    {
        var count = 0;
        for (var band = 0; band < layout.Scalefactors; band++)
        {
            if (_amplified[band])
            {
                _scalefactor[band]++;
                count++;
            }
        }

        return count is > 0 && count < layout.Scalefactors;
    }
}
