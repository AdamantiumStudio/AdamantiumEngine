using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>One channel of a granule as Layer III writes it: its side information, its scalefactors, and its lines
/// quantized, the signs taken from the lines themselves; the quadruples end where the zeros begin.</summary>
internal sealed class Mp3QuantizedGranule
{
    public const int Lines = 576;
    public const int Scalefactors = 21;

    public Mp3Granule Info;

    public int[] Values { get; } = new int[Lines];

    public float[] Signs { get; } = new float[Lines];

    public int[] Scalefactor { get; } = new int[Scalefactors];

    public int QuadruplesEnd { get; set; }

    public int Part2Length => 11 * Mp3Tables.Slen1[Info.ScalefacCompress] + 10 * Mp3Tables.Slen2[Info.ScalefacCompress];

    /// <summary>Nothing heard: no bits at all.</summary>
    public void Silence()
    {
        Info = new Mp3Granule { GlobalGain = 210 };
        Array.Clear(Values);
        Array.Clear(Scalefactor);
        QuadruplesEnd = 0;
    }

    /// <summary>The scalefactors, then the big values by their regions' tables, then the quadruples.</summary>
    public void WriteMainData(Mp3BitWriter writer, Mp3Bands bands)
    {
        var start = writer.Position;
        var slen1 = Mp3Tables.Slen1[Info.ScalefacCompress];
        var slen2 = Mp3Tables.Slen2[Info.ScalefacCompress];
        for (var band = 0; band < Scalefactors; band++)
        {
            writer.Write(Scalefactor[band], band < 11 ? slen1 : slen2);
        }

        var bigEnd = Info.BigValues * 2;
        var region1 = Math.Min(bigEnd, bands.Long[Math.Min(Info.Region0Count + 1, 22)]);
        var region2 = Math.Min(bigEnd, bands.Long[Math.Min(Info.Region0Count + Info.Region1Count + 2, 22)]);
        Mp3HuffmanCodes.WritePairs(writer, Values, Signs, 0, region1, Info.Table0);
        Mp3HuffmanCodes.WritePairs(writer, Values, Signs, region1, region2, Info.Table1);
        Mp3HuffmanCodes.WritePairs(writer, Values, Signs, region2, bigEnd, Info.Table2);
        Mp3HuffmanCodes.WriteQuadruples(writer, Values, Signs, bigEnd, QuadruplesEnd, Info.Count1TableB);
        if (writer.Position - start != Info.Part23Length)
        {
            throw new InvalidOperationException("A granule's bits were not what were counted.");
        }
    }
}
