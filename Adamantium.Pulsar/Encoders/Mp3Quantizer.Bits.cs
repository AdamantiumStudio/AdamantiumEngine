using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>What the quantized lines spend: the big values in up to three regions - two where the granule switches
/// windows - each by its cheapest table, then the quadruples of ones and zeros, then the zeros, which cost nothing.
/// </summary>
internal sealed partial class Mp3Quantizer
{
    private const int Never = 1 << 24;
    private const int LongBands = 22;

    private static readonly int[] Tables = Mp3HuffmanCodes.Tables;

    private readonly int[] _bandLargest = new int[LongBands];
    private readonly int[] _tableBits = new int[Tables.Length * (LongBands + 1)];

    private static int SignsOf(int[] values, int from, int to)
    {
        var signs = 0;
        for (var at = from; at < to; at++)
        {
            signs += values[at] != 0 ? 1 : 0;
        }

        return signs;
    }

    private static int LargestOf(int[] values, int from, int to)
    {
        var largest = 0;
        for (var at = from; at < to; at++)
        {
            largest = Math.Max(largest, values[at]);
        }

        return largest;
    }

    private static int RegionBits(int[] values, int from, int to, out int table)
    {
        table = Mp3HuffmanCodes.BestTable(values, from, to, LargestOf(values, from, to), out var bits);
        return bits;
    }

    private static int DivideSwitching(int[] values, Mp3Layout layout, int bigEnd, ref Mp3Granule info)
    {
        var region1 = Math.Min(bigEnd, layout.SecondRegion);
        info.Table2 = 0;
        return RegionBits(values, 0, region1, out info.Table0) + RegionBits(values, region1, bigEnd, out info.Table1);
    }

    private static int Divide(int[] values, Mp3Bands bands, int bigEnd, int touched, ref Mp3Granule info)
    {
        info.Region0Count = Math.Clamp((touched + 1) / 3 - 1, 0, 15);
        info.Region1Count = Math.Clamp((touched + 1) * 2 / 3 - info.Region0Count - 2, 0, 7);
        var region1 = Math.Min(bigEnd, bands.Long[Math.Min(info.Region0Count + 1, LongBands)]);
        var region2 = Math.Min(bigEnd, bands.Long[Math.Min(info.Region0Count + info.Region1Count + 2, LongBands)]);
        var bits = RegionBits(values, 0, region1, out info.Table0);
        bits += RegionBits(values, region1, region2, out info.Table1);
        return bits + RegionBits(values, region2, bigEnd, out info.Table2);
    }

    private int CountBits(int[] values, Mp3Layout layout, ref Mp3Granule info, out int quadruplesEnd, bool everyDivision)
    {
        var end = Lines;
        while (end > 0 && (values[end - 1] | values[end - 2]) == 0)
        {
            end -= 2;
        }

        var bigEnd = end;
        while (bigEnd >= 4 && (values[bigEnd - 1] | values[bigEnd - 2] | values[bigEnd - 3] | values[bigEnd - 4]) <= 1)
        {
            bigEnd -= 4;
        }

        quadruplesEnd = end;
        Mp3HuffmanCodes.QuadrupleBitsOf(values, bigEnd, end, out var bitsA, out var bitsB);
        info.Count1TableB = bitsB < bitsA;
        info.BigValues = bigEnd / 2;
        var bits = Math.Min(bitsA, bitsB) + SignsOf(values, 0, end);
        if (info.WindowSwitching)
        {
            return bits + DivideSwitching(values, layout, bigEnd, ref info);
        }

        var bands = layout.Source;
        var touched = 0;
        while (touched < LongBands && bands.Long[touched] < bigEnd)
        {
            touched++;
        }

        return bits + (everyDivision
            ? DivideBest(values, bands, bigEnd, touched, ref info)
            : Divide(values, bands, bigEnd, touched, ref info));
    }

    private int DivideBest(int[] values, Mp3Bands bands, int bigEnd, int touched, ref Mp3Granule info)
    {
        var stride = LongBands + 1;
        for (var band = 0; band < touched; band++)
        {
            var from = bands.Long[band];
            var to = Math.Min(bands.Long[band + 1], bigEnd);
            var largest = _bandLargest[band] = LargestOf(values, from, to);
            for (var index = 0; index < Tables.Length; index++)
            {
                var table = Tables[index];
                var spent = largest <= Mp3HuffmanCodes.LargestOf(table) ? Mp3HuffmanCodes.BitsOf(values, from, to, table) : Never;
                _tableBits[index * stride + band + 1] = _tableBits[index * stride + band] + spent;
            }
        }

        var best = int.MaxValue;
        for (var region0 = 0; region0 < 16; region0++)
        {
            var first = Math.Min(region0 + 1, touched);
            var bits0 = BestOver(0, first, out var table0);
            for (var region1 = 0; region1 < 8; region1++)
            {
                var second = Math.Max(first, Math.Min(region0 + region1 + 2, touched));
                var bits = bits0 + BestOver(first, second, out var table1) + BestOver(second, touched, out var table2);
                if (bits < best)
                {
                    best = bits;
                    info.Region0Count = region0;
                    info.Region1Count = region1;
                    info.Table0 = table0;
                    info.Table1 = table1;
                    info.Table2 = table2;
                }
            }
        }

        return best;
    }

    private int BestOver(int from, int to, out int table)
    {
        table = 0;
        var largest = 0;
        for (var band = from; band < to; band++)
        {
            largest = Math.Max(largest, _bandLargest[band]);
        }

        if (largest == 0)
        {
            return 0;
        }

        var stride = LongBands + 1;
        var best = int.MaxValue;
        for (var index = 0; index < Tables.Length; index++)
        {
            var bits = _tableBits[index * stride + to] - _tableBits[index * stride + from];
            if (bits < best)
            {
                best = bits;
                table = Tables[index];
            }
        }

        return best;
    }
}
