using System.Numerics;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>How a granule's lines fall into the bands its noise and scalefactors are reckoned by, in the order the lines
/// are written: a long block's 22 bands, 21 with scalefactors; or a short block's 13 by each of its three windows, band
/// by band, 36 with scalefactors. The first 11 long or 18 short reach 15, the rest 7. MPEG-1 gives them two lengths by
/// scalefac_compress; the lower rates four parts, of 6, 5, 5 and 5 long bands or 9 short ones each, their lengths packed
/// in scalefac_compress below 400. A granule switching windows has its second region where its fixed bands say.
/// </summary>
internal sealed class Mp3Layout
{
    private static readonly int[] LongParts = [6, 5, 5, 5];
    private static readonly int[] ShortParts = [9, 9, 9, 9];

    private readonly bool _isFirst;
    private readonly int[] _partOf;

    public Mp3Layout(Mp3Bands bands, bool isShort, bool isFirst)
    {
        Source = bands;
        IsShort = isShort;
        _isFirst = isFirst;
        SecondRegion = isShort ? bands.Short[3] * 3 : bands.Long[8];
        if (!isShort)
        {
            Bands = 22;
            Bounds = [.. bands.Long];
            Scalefactors = 21;
            Lower = 11;
        }
        else
        {
            Bands = 39;
            Bounds = new int[Bands + 1];
            for (var band = 0; band < 13; band++)
            {
                var width = bands.Short[band + 1] - bands.Short[band];
                for (var window = 0; window < 3; window++)
                {
                    Bounds[band * 3 + window] = bands.Short[band] * 3 + window * width;
                }
            }

            Bounds[Bands] = Mp3QuantizedGranule.Lines;
            Scalefactors = 36;
            Lower = 18;
        }

        _partOf = new int[Scalefactors];
        var parts = isShort ? ShortParts : LongParts;
        for (int part = 0, band = 0; part < parts.Length; part++)
        {
            for (var count = 0; count < parts[part]; count++)
            {
                _partOf[band++] = part;
            }
        }
    }

    public Mp3Bands Source { get; }

    public bool IsShort { get; }

    public int Bands { get; }

    public int[] Bounds { get; }

    public int Scalefactors { get; }

    public int Lower { get; }

    public int SecondRegion { get; }

    public int MostOf(int band) => band < Lower ? 15 : 7;

    /// <summary>The bits the band's scalefactor is written in.</summary>
    public int SlenOf(int compress, int band)
    {
        if (_isFirst)
        {
            return band < Lower ? Mp3Tables.Slen1[compress] : Mp3Tables.Slen2[compress];
        }

        return _partOf[band] switch
        {
            0 => (compress >> 4) / 5,
            1 => (compress >> 4) % 5,
            2 => (compress & 15) >> 2,
            _ => compress & 3,
        };
    }

    public int Part2Length(int compress)
    {
        var length = 0;
        for (var band = 0; band < Scalefactors; band++)
        {
            length += SlenOf(compress, band);
        }

        return length;
    }

    /// <summary>Of scalefac_compress, the one spending the fewest bits that holds the scalefactors; -1 where none does.
    /// </summary>
    public int CompressOf(int[] scalefactor)
    {
        Span<int> most = stackalloc int[4];
        for (var band = 0; band < Scalefactors; band++)
        {
            var part = _isFirst ? (band < Lower ? 0 : 1) : _partOf[band];
            most[part] = Math.Max(most[part], scalefactor[band]);
        }

        if (!_isFirst)
        {
            Span<int> slen = stackalloc int[4];
            for (var part = 0; part < 4; part++)
            {
                slen[part] = 32 - BitOperations.LeadingZeroCount((uint)most[part]);
                if (slen[part] > (part < 2 ? 4 : 3))
                {
                    return -1;
                }
            }

            return (slen[0] * 5 + slen[1]) << 4 | slen[2] << 2 | slen[3];
        }

        var best = -1;
        for (var compress = 0; compress < 16; compress++)
        {
            if (most[0] < 1 << Mp3Tables.Slen1[compress] && most[1] < 1 << Mp3Tables.Slen2[compress] &&
                (best < 0 || Part2Length(compress) < Part2Length(best)))
            {
                best = compress;
            }
        }

        return best;
    }
}
