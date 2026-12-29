namespace Adamantium.Pulsar.Encoders;

/// <summary>One audio packet (Vorbis I, 4.3): each channel's block windowed and transformed, the noise each band of its
/// lines hides found, and the floor fitted under the step that noise allows - uniform quantization by a step s adds s
/// squared over 12 - then fitted again a few times by the noise each band's lines, divided by the floor and rounded,
/// really have: lower where they have too much, higher where far less. A channel quantized to nothing has no floor.
/// Two channels are coupled as magnitude and angle, losing nothing (4.3.5 read backwards) - above the point stereo line
/// of a low quality made one first - then all are interleaved into one residue.</summary>
internal sealed partial class VorbisEncoder
{
    private const int FitRounds = 4;

    private void EncodeBlock(VorbisBlockSize size, float[] window, int start, bool previousLong, bool nextLong)
    {
        _bits.Clear();
        _bits.WriteFlag(false);
        _bits.Write((uint)size.Mode, 1);
        if (size.Mode == _long.Mode)
        {
            _bits.WriteFlag(previousLong);
            _bits.WriteFlag(nextLong);
        }

        var lines = size.Lines;
        var anyUsed = false;
        for (var channel = 0; channel < _channels; channel++)
        {
            var history = _history[channel];
            for (var index = 0; index < 2 * lines; index++)
            {
                _block[index] = history[start + index] * window[index];
            }

            size.Transform.Forward(_block.AsSpan(0, 2 * lines), _lines);
            _lines.AsSpan(size.Lowpass, lines - size.Lowpass).Clear();
            _used[channel] = Quantize(size, channel);
            anyUsed |= _used[channel];
        }

        for (var channel = 0; channel < _channels; channel++)
        {
            if (_used[channel])
            {
                size.Floor.Write(_bits, _valueBook, _patternBook, channel);
            }
            else
            {
                _bits.WriteFlag(false);
            }
        }

        if (!anyUsed)
        {
            return;
        }

        if (_channels == 2)
        {
            if (_used[0] && _used[1])
            {
                Merge(_quantized[0], _quantized[1], size.PointStereo, size.Lowpass);
            }

            Couple(_quantized[0], _quantized[1], lines);
        }

        for (var line = 0; line < lines; line++)
        {
            for (var channel = 0; channel < _channels; channel++)
            {
                _interleaved[line * _channels + channel] = _quantized[channel][line];
            }
        }

        size.Residue.Write(_bits, _residueBooks, _interleaved);
    }

    private bool Quantize(VorbisBlockSize size, int channel)
    {
        var largest = VorbisResidueEncoder.Largest / 2;
        var bounds = size.Psychoacoustics.Bounds;
        var bands = size.Psychoacoustics.Count;
        size.Psychoacoustics.Analyze(_lines, _allowed, channel);
        (size == _long ? _short : _long).Psychoacoustics.Forget(channel);
        for (var band = 0; band < bands; band++)
        {
            _allowed[band] *= _margin;
            _scale[band] = 1;
        }

        var floor = _floors[channel];
        var quantized = _quantized[channel];
        var used = false;
        for (var round = 0; round < FitRounds; round++)
        {
            for (var band = 0; band < bands; band++)
            {
                var width = bounds[band + 1] - bounds[band];
                _steps.AsSpan(bounds[band], width).Fill(MathF.Sqrt(12 * _allowed[band] / width) * _scale[band]);
            }

            size.Floor.Fit(channel, _lines, _steps.AsSpan(0, size.Lines), floor);
            used = false;
            for (var band = 0; band < bands; band++)
            {
                var noise = 0f;
                for (var line = bounds[band]; line < bounds[band + 1]; line++)
                {
                    var value = (int)Math.Clamp(MathF.Round(_lines[line] / floor[line]), -largest, largest);
                    quantized[line] = value;
                    used |= value != 0;
                    var error = _lines[line] - value * floor[line];
                    noise += error * error;
                }

                // Too much noise: the step down as far as noise goes with its square; much less than allowed: up.
                var ratio = noise / _allowed[band];
                _scale[band] *= ratio > 1 ? Math.Max(0.5f, 1 / MathF.Sqrt(ratio)) : ratio < 0.5f ? 1.25f : 1;
            }
        }

        return used;
    }

    private static void Merge(int[] left, int[] right, int from, int to)
    {
        // Point stereo: one residue for both, each channel's own floor giving it its loudness.
        for (var line = from; line < to; line++)
        {
            left[line] = right[line] = (int)MathF.Round((left[line] + right[line]) / 2f);
        }
    }

    private static void Couple(int[] magnitudes, int[] angles, int lines)
    {
        for (var line = 0; line < lines; line++)
        {
            var left = magnitudes[line];
            var right = angles[line];
            if (Math.Abs(left) > Math.Abs(right))
            {
                magnitudes[line] = left;
                angles[line] = left > 0 ? left - right : right - left;
            }
            else
            {
                magnitudes[line] = right;
                angles[line] = right > 0 ? left - right : right - left;
            }
        }
    }
}
