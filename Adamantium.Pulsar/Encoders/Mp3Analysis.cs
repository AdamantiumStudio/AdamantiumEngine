using System.Numerics;
using System.Runtime.InteropServices;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>The polyphase analysis filter of one channel, ISO/IEC 11172-3 annex C.1.3: each 32 samples to 32 subband
/// samples. Its window is the synthesis window over 32; its matrix M[k][i] = cos((2k + 1)(i - 16) pi / 64).</summary>
internal sealed class Mp3Analysis
{
    private const int Subbands = 32;
    private const int Length = 512;

    private static readonly float[] Window = [.. Mp3Tables.SynthesisWindow.Select(value => value / 32)];
    private static readonly float[] Matrix = MatrixOf();

    private readonly float[] _samples = new float[2 * Length];
    private readonly float[] _sums = new float[64];
    private int _at;

    /// <summary>32 samples, the oldest first, to the 32 subbands' next samples.</summary>
    public void Analyze(ReadOnlySpan<float> samples, Span<float> subbands)
    {
        _at = (_at - Subbands) & (Length - 1);
        for (var index = 0; index < Subbands; index++)
        {
            _samples[_at + index] = _samples[_at + Length + index] = samples[Subbands - 1 - index];
        }

        var held = _samples.AsSpan(_at, Length);
        for (var at = 0; at < 64; at++)
        {
            var sum = 0f;
            for (var part = 0; part < 8; part++)
            {
                sum += Window[at + 64 * part] * held[at + 64 * part];
            }

            _sums[at] = sum;
        }

        var sums = MemoryMarshal.Cast<float, Vector<float>>(_sums.AsSpan());
        for (var subband = 0; subband < Subbands; subband++)
        {
            var row = MemoryMarshal.Cast<float, Vector<float>>(Matrix.AsSpan(subband * 64, 64));
            var total = Vector<float>.Zero;
            for (var index = 0; index < row.Length; index++)
            {
                total += row[index] * sums[index];
            }

            subbands[subband] = Vector.Sum(total);
        }
    }

    private static float[] MatrixOf()
    {
        var matrix = new float[Subbands * 64];
        for (var subband = 0; subband < Subbands; subband++)
        {
            for (var at = 0; at < 64; at++)
            {
                matrix[subband * 64 + at] = (float)Math.Cos((2 * subband + 1) * (at - 16) * Math.PI / 64);
            }
        }

        return matrix;
    }
}
