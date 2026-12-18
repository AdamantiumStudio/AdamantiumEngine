using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>How a granule's lines fall into the bands its noise and scalefactors are reckoned by, in the order the lines
/// are written: a long block's 22 bands, 21 with scalefactors, 11 of them of slen1; or a short block's 13 by each of
/// its three windows, band by band, 36 with scalefactors, 18 of them of slen1. A granule switching windows has its
/// second region where its fixed bands say.</summary>
internal sealed class Mp3Layout
{
    public Mp3Layout(Mp3Bands bands, bool isShort)
    {
        Source = bands;
        IsShort = isShort;
        SecondRegion = isShort ? bands.Short[3] * 3 : bands.Long[8];
        if (!isShort)
        {
            Bands = 22;
            Bounds = [.. bands.Long];
            Scalefactors = 21;
            Lower = 11;
            Window = [.. Enumerable.Repeat(-1, Bands)];
            return;
        }

        Bands = 39;
        Bounds = new int[Bands + 1];
        Window = new int[Bands];
        for (var band = 0; band < 13; band++)
        {
            var width = bands.Short[band + 1] - bands.Short[band];
            for (var window = 0; window < 3; window++)
            {
                Bounds[band * 3 + window] = bands.Short[band] * 3 + window * width;
                Window[band * 3 + window] = window;
            }
        }

        Bounds[Bands] = Mp3QuantizedGranule.Lines;
        Scalefactors = 36;
        Lower = 18;
    }

    public Mp3Bands Source { get; }

    public bool IsShort { get; }

    public int Bands { get; }

    public int[] Bounds { get; }

    public int Scalefactors { get; }

    public int Lower { get; }

    public int[] Window { get; }

    public int SecondRegion { get; }

    public int Part2Length(int compress) =>
        Lower * Mp3Tables.Slen1[compress] + (Scalefactors - Lower) * Mp3Tables.Slen2[compress];
}
