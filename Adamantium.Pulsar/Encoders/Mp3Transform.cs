using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>The hybrid filter bank's transform of one channel, as the decoder's undoes it: each subband's 18 samples of a
/// granule, after the granule before, to 18 lines - or three times 6 in a short block - every other sample of the odd
/// subbands turned over first, and the long blocks' aliasing between subbands taken out after. A short block's lines
/// are given as they are written: band by band, window by window within each.</summary>
internal sealed class Mp3Transform(Mp3Bands bands)
{
    public const int Lines = 576;

    private const int Subbands = 32;
    private const int SubbandLines = 18;
    private const float LongScale = 2f / 18;
    private const float ShortScale = 2f / 6;

    private readonly float[] _previous = new float[Lines];
    private readonly float[] _block = new float[2 * SubbandLines];
    private readonly float[] _short = new float[Lines];

    /// <summary>The granule's subband samples, time by time - 32 each - to its lines.</summary>
    public void Transform(ReadOnlySpan<float> granule, int blockType, Span<float> lines)
    {
        var transformed = blockType == 2 ? _short.AsSpan() : lines;
        for (var subband = 0; subband < Subbands; subband++)
        {
            var previous = _previous.AsSpan(subband * SubbandLines, SubbandLines);
            previous.CopyTo(_block);
            for (var time = 0; time < SubbandLines; time++)
            {
                var sample = granule[time * Subbands + subband];
                previous[time] = _block[SubbandLines + time] = (subband & time & 1) != 0 ? -sample : sample;
            }

            var target = transformed.Slice(subband * SubbandLines, SubbandLines);
            if (blockType == 2)
            {
                TransformShort(target);
            }
            else
            {
                TransformLong(target, Mp3Tables.LongWindows[blockType]);
            }
        }

        if (blockType != 2)
        {
            RemoveAliasing(lines);
            return;
        }

        for (var band = 0; band < 13; band++)
        {
            var bandStart = bands.Short[band];
            var width = bands.Short[band + 1] - bandStart;
            for (var window = 0; window < 3; window++)
            {
                for (var at = 0; at < width; at++)
                {
                    var frequency = bandStart + at;
                    lines[bandStart * 3 + window * width + at] =
                        _short[frequency / 6 * SubbandLines + window * 6 + frequency % 6];
                }
            }
        }
    }

    private static void RemoveAliasing(Span<float> lines)
    {
        for (var subband = 1; subband < Subbands; subband++)
        {
            for (var at = 0; at < 8; at++)
            {
                var lower = subband * SubbandLines - 1 - at;
                var upper = subband * SubbandLines + at;
                var down = lines[lower];
                var up = lines[upper];
                lines[lower] = down * Mp3Tables.AliasCs[at] + up * Mp3Tables.AliasCa[at];
                lines[upper] = up * Mp3Tables.AliasCs[at] - down * Mp3Tables.AliasCa[at];
            }
        }
    }

    private void TransformLong(Span<float> lines, float[] window)
    {
        for (var line = 0; line < SubbandLines; line++)
        {
            var sum = 0f;
            for (var at = 0; at < 2 * SubbandLines; at++)
            {
                sum += window[at] * _block[at] * Mp3Tables.LongCosines[at * SubbandLines + line];
            }

            lines[line] = sum * LongScale;
        }
    }

    private void TransformShort(Span<float> lines)
    {
        for (var window = 0; window < 3; window++)
        {
            for (var line = 0; line < 6; line++)
            {
                var sum = 0f;
                for (var at = 0; at < 12; at++)
                {
                    sum += Mp3Tables.ShortWindow[at] * _block[6 + window * 6 + at] * Mp3Tables.ShortCosines[at * 6 + line];
                }

                lines[window * 6 + line] = sum * ShortScale;
            }
        }
    }
}
