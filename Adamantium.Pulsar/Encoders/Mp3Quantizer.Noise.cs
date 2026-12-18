using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>Quantizing for the noise rather than for the bits: each band's coarsest step whose noise stays under what it
/// may have, the global gain the coarsest all bands allow, and the scalefactors making up each band's difference - in
/// steps of two or, where they would not reach, of four. Past what a granule holds, every band is made coarser alike.
/// </summary>
internal sealed partial class Mp3Quantizer
{
    private const int MostPart23 = 4095;

    private readonly int[] _coarsest = new int[39];
    private readonly int[] _trial = new int[Mp3QuantizedGranule.MostScalefactors];

    /// <summary>The lines quantized with the fewest bits that hold each band's noise under what is allowed.</summary>
    public void QuantizeToNoise(ReadOnlySpan<float> lines, ReadOnlySpan<float> allowed, Mp3Layout layout, int blockType,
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
        var lowest = LowestGain(_xr34);
        var coarsestOfAll = lowest;
        for (var band = 0; band < layout.Bands; band++)
        {
            _coarsest[band] = CoarsestStep(lines, layout.Bounds[band], layout.Bounds[band + 1], allowed[band], lowest);
            coarsestOfAll = Math.Max(coarsestOfAll, _coarsest[band]);
        }

        var best = int.MaxValue;
        for (var unit = 2; unit <= 4; unit += 2)
        {
            var gain = GainFor(layout, unit, coarsestOfAll);
            for (var band = 0; band < layout.Scalefactors; band++)
            {
                _trial[band] = Math.Clamp((gain - _coarsest[band] + unit - 1) / unit, 0, (gain - lowest) / unit);
            }

            var compress = CompressOf(layout, _trial);
            var part2 = layout.Part2Length(compress);
            int spent;
            while ((spent = QuantizeWith(layout, unit, gain)) + part2 > MostPart23 && gain < 255)
            {
                gain++;
            }

            if (spent + part2 < best)
            {
                best = spent + part2;
                _values.CopyTo(granule.Values, 0);
                _trial.CopyTo(granule.Scalefactor, 0);
                granule.Info = _info;
                granule.Info.GlobalGain = gain;
                granule.Info.ScalefacCompress = compress;
                granule.Info.ScalefacScale = unit == 4;
                granule.Part2Length = part2;
            }
        }

        var huffman = CountBits(granule.Values, layout, ref granule.Info, out var end, everyDivision: true);
        granule.QuadruplesEnd = end;
        granule.Info.Part23Length = granule.Part2Length + huffman;
    }

    private static int LowestGain(float[] xr34)
    {
        var largest = 0f;
        foreach (var value in xr34)
        {
            largest = Math.Max(largest, value);
        }

        var low = (int)Math.Floor(210 - Math.Log2((Mp3HuffmanCodes.Largest + 1 - Rounding) / largest) / 0.1875) + 1;
        low = Math.Clamp(low, 0, 255);
        while (low < 255 && largest * StepOf(low) + Rounding >= Mp3HuffmanCodes.Largest + 1)
        {
            low++;
        }

        return low;
    }

    private int GainFor(Mp3Layout layout, int unit, int coarsestOfAll)
    {
        var gain = coarsestOfAll;
        for (var band = 0; band < layout.Bands; band++)
        {
            var reach = band >= layout.Scalefactors ? 0 : band < layout.Lower ? 15 : 7;
            gain = Math.Min(gain, _coarsest[band] + unit * reach);
        }

        return gain;
    }

    private int CoarsestStep(ReadOnlySpan<float> lines, int from, int to, float allowed, int lowest)
    {
        var low = lowest;
        var high = 255;
        if (NoiseAt(lines, from, to, high) <= allowed)
        {
            return high;
        }

        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (NoiseAt(lines, from, to, middle) <= allowed)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    private float NoiseAt(ReadOnlySpan<float> lines, int from, int to, int gain)
    {
        var step = StepOf(gain);
        var size = MathF.Pow(2, 0.25f * (gain - 210));
        var noise = 0f;
        for (var at = from; at < to; at++)
        {
            var value = Math.Min((int)(_xr34[at] * step + Rounding), Mp3HuffmanCodes.Largest);
            var error = MathF.Abs(lines[at]) - Mp3Tables.Power43(value) * size;
            noise += error * error;
        }

        return noise;
    }

    private int QuantizeWith(Mp3Layout layout, int unit, int gain)
    {
        for (var band = 0; band < layout.Bands; band++)
        {
            var scalefactor = band < layout.Scalefactors ? _trial[band] : 0;
            var step = StepOf(gain - unit * scalefactor);
            for (var at = layout.Bounds[band]; at < layout.Bounds[band + 1]; at++)
            {
                _values[at] = Math.Min((int)(_xr34[at] * step + Rounding), Mp3HuffmanCodes.Largest);
            }
        }

        return CountBits(_values, layout, ref _info, out _quadruplesEnd, everyDivision: false);
    }
}
