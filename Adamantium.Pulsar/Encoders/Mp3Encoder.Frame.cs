using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>A frame of two granules: the masking of each, the middle and the side where they cost less than left and
/// right, then the bits. At a constant bitrate each granule gets its part of the frame, more from the reservoir where
/// its perceptual entropy asks, and what the reservoir holds past its limit is spent. Following the sound, each granule
/// is quantized for its noise and the frame is the least bitrate that holds it with what the reservoir has; where even
/// the most does not, or the least leaves more than the reservoir holds, it is shared out as at a constant bitrate - the
/// bits a steady tone does not ask for are not thrown away. A 44.1 kHz frame at a constant bitrate is a byte longer
/// where the bytes so far fall short of the bitrate's.</summary>
internal sealed partial class Mp3Encoder
{
    private const int MostGranuleBits = 4095;
    private const int DecoderBufferBits = 7680;
    private const int MostBitrateIndex = 14;
    private const int MidSide = 2;
    private const float Half = 0.70710678f;

    private readonly Mp3BitWriter _sideInfo = new(32);
    private readonly Mp3BitWriter _mainData = new(4 * 4096);
    private readonly byte[] _header = new byte[Mp3FrameHeader.Length];
    private readonly float[] _entropy = new float[4];
    private readonly float[] _midSideEntropy = new float[4];
    private readonly float[] _mid = new float[2 * Granule];
    private readonly float[] _side = new float[2 * Granule];
    private readonly float[] _midSideAllowed = new float[2 * MostBands];
    private readonly Mp3TableOfContents _toc = new();
    private readonly int _reservoirLimit;
    private long _padding;
    private long _bytesBegun;

    private Mp3FrameHeader HeaderOf(int bitrateIndex, bool padded, int modeExtension = 0) =>
        Mp3FrameHeader.Create(_version, bitrateIndex, _rateIndex, padded, _mode, modeExtension);

    private void EncodeFrame()
    {
        for (var granule = 0; granule < _granulesPerFrame; granule++)
        {
            for (var channel = 0; channel < _channels; channel++)
            {
                var allowed = AllowedOf(granule, channel);
                _entropy[granule * _channels + channel] = _psychoacoustics[channel].Analyze(LinesOf(granule, channel),
                    LayoutOf(_blockType[granule]), allowed);
                if (_variable)
                {
                    for (var band = 0; band < MostBands; band++)
                    {
                        allowed[band] *= _margin;
                    }
                }
            }
        }

        var midSide = _channels == 2 && ChooseMidSide();
        var needed = 0;
        var bitrateIndex = _variable ? QuantizeToNoise(out needed) : _bitrateIndex;
        var fitted = _variable && bitrateIndex > 0;
        bitrateIndex = bitrateIndex > 0 ? bitrateIndex : MostBitrateIndex;
        var header = HeaderOf(bitrateIndex, !_variable && PaddingNext(), midSide ? MidSide : 0);
        header.WriteTo(_header);
        var length = header.FrameLength;
        _toc.Add(_frames, _infoFrame.Length + _bytesBegun);
        _bytesBegun += length;
        var mainDataBegin = _bitstream.Begin(_header, _sideInfoLength, length);
        var slot = length - Mp3FrameHeader.Length - _sideInfoLength;
        if (!fitted || needed < 8 * (mainDataBegin + slot - _bitstream.Farthest))
        {
            QuantizeToBits(8 * mainDataBegin, 8 * slot / _granulesPerFrame,
                _variable ? 8 * _bitstream.Farthest : _reservoirLimit);
        }

        WriteSideInfo(mainDataBegin);
        _bitstream.SetSideInfo(_sideInfo.Bytes);
        _mainData.Clear();
        for (var index = 0; index < _granules.Length; index++)
        {
            _granules[index].WriteMainData(_mainData, LayoutOf(_blockType[index / _channels]));
        }

        _bitstream.Write(_mainData.Bytes);
        _frames++;
    }

    private bool PaddingNext()
    {
        var plain = HeaderOf(_bitrateIndex, false);
        _padding += plain.Samples / 8 * plain.Bitrate % plain.SampleRate;
        if (_padding < plain.SampleRate)
        {
            return false;
        }

        _padding -= plain.SampleRate;
        return true;
    }

    private int QuantizeToNoise(out int needed)
    {
        needed = 0;
        for (var index = 0; index < _granules.Length; index++)
        {
            var granule = index / _channels;
            var channel = index % _channels;
            _quantizer.QuantizeToNoise(LinesOf(granule, channel), AllowedOf(granule, channel), LayoutOf(_blockType[granule]),
                _blockType[granule], _granules[index]);
            needed += _granules[index].Info.Part23Length;
        }

        var free = Math.Min(_bitstream.Free, _bitstream.Farthest);
        for (var index = 1; index <= MostBitrateIndex; index++)
        {
            var slot = HeaderOf(index, false).FrameLength - Mp3FrameHeader.Length - _sideInfoLength;
            if (needed <= 8 * (slot + free))
            {
                return index;
            }
        }

        return 0;
    }

    private void QuantizeToBits(int free, int mean, int reservoirLimit)
    {
        var forced = Math.Max(0, free - reservoirLimit);
        for (var granule = 0; granule < _granulesPerFrame; granule++)
        {
            var entropy = 0f;
            for (var channel = 0; channel < _channels; channel++)
            {
                entropy += _entropy[granule * _channels + channel];
            }

            var forcedNow = granule == _granulesPerFrame - 1 ? forced : forced / 2;
            forced -= forcedNow;
            var wanted = Math.Max(0, (int)entropy - mean);
            var drawn = Math.Min(free, Math.Min(wanted, free * 3 / 5) + forcedNow);
            var bits = Math.Min(mean + drawn, MostGranuleBits * _channels);
            var spent = 0;
            for (var channel = 0; channel < _channels; channel++)
            {
                var share = entropy > 0 ? _entropy[granule * _channels + channel] / entropy : 1f / _channels;
                var channelBits = channel == _channels - 1
                    ? bits - spent
                    : (int)(bits * Math.Clamp(share, 0.25f, 0.75f));
                var coded = _granules[granule * _channels + channel];
                _quantizer.Quantize(LinesOf(granule, channel), AllowedOf(granule, channel), LayoutOf(_blockType[granule]),
                    _blockType[granule], Math.Min(channelBits, MostGranuleBits), coded);
                spent += coded.Info.Part23Length;
            }

            free += mean - spent;
        }
    }

    private bool ChooseMidSide()
    {
        var leftRight = 0f;
        var midSide = 0f;
        for (var granule = 0; granule < _granulesPerFrame; granule++)
        {
            var layout = LayoutOf(_blockType[granule]);
            var left = LinesOf(granule, 0);
            var right = LinesOf(granule, 1);
            var mid = _mid.AsSpan(granule * Granule, Granule);
            var side = _side.AsSpan(granule * Granule, Granule);
            for (var line = 0; line < Granule; line++)
            {
                mid[line] = (left[line] + right[line]) * Half;
                side[line] = (left[line] - right[line]) * Half;
            }

            // Left and right each get half the noise of both: neither may have more than either side hides.
            var leftAllowed = AllowedOf(granule, 0);
            var rightAllowed = AllowedOf(granule, 1);
            var allowed = _midSideAllowed.AsSpan(granule * MostBands, MostBands);
            for (var band = 0; band < layout.Bands; band++)
            {
                allowed[band] = Math.Min(leftAllowed[band], rightAllowed[band]);
            }

            leftRight += _entropy[granule * 2] + _entropy[granule * 2 + 1];
            _midSideEntropy[granule * 2] = Mp3Psychoacoustics.EntropyOf(mid, layout, allowed);
            _midSideEntropy[granule * 2 + 1] = Mp3Psychoacoustics.EntropyOf(side, layout, allowed);
            midSide += _midSideEntropy[granule * 2] + _midSideEntropy[granule * 2 + 1];
        }

        if (midSide >= leftRight)
        {
            return false;
        }

        for (var granule = 0; granule < _granulesPerFrame; granule++)
        {
            _mid.AsSpan(granule * Granule, Granule).CopyTo(LinesOf(granule, 0));
            _side.AsSpan(granule * Granule, Granule).CopyTo(LinesOf(granule, 1));
            var allowed = _midSideAllowed.AsSpan(granule * MostBands, MostBands);
            allowed.CopyTo(AllowedOf(granule, 0));
            allowed.CopyTo(AllowedOf(granule, 1));
        }

        _midSideEntropy.CopyTo(_entropy, 0);
        return true;
    }

    private void WriteSideInfo(int mainDataBegin)
    {
        var isFirst = _granulesPerFrame == 2;
        _sideInfo.Clear();
        if (isFirst)
        {
            _sideInfo.Write(mainDataBegin, 9);
            _sideInfo.Write(0, _channels == 1 ? 5 : 3);
            _sideInfo.Write(0, 4 * _channels);
        }
        else
        {
            _sideInfo.Write(mainDataBegin, 8);
            _sideInfo.Write(0, _channels == 1 ? 1 : 2);
        }

        foreach (var coded in _granules)
        {
            ref readonly var info = ref coded.Info;
            _sideInfo.Write(info.Part23Length, 12);
            _sideInfo.Write(info.BigValues, 9);
            _sideInfo.Write(info.GlobalGain, 8);
            _sideInfo.Write(info.ScalefacCompress, isFirst ? 4 : 9);
            _sideInfo.WriteBit(info.WindowSwitching);
            if (info.WindowSwitching)
            {
                _sideInfo.Write(info.BlockType, 2);
                _sideInfo.WriteBit(info.Mixed);
                _sideInfo.Write(info.Table0, 5);
                _sideInfo.Write(info.Table1, 5);
                _sideInfo.Write(info.SubblockGain0, 3);
                _sideInfo.Write(info.SubblockGain1, 3);
                _sideInfo.Write(info.SubblockGain2, 3);
            }
            else
            {
                _sideInfo.Write(info.Table0, 5);
                _sideInfo.Write(info.Table1, 5);
                _sideInfo.Write(info.Table2, 5);
                _sideInfo.Write(info.Region0Count, 4);
                _sideInfo.Write(info.Region1Count, 3);
            }

            if (isFirst)
            {
                _sideInfo.WriteBit(info.Preflag);
            }

            _sideInfo.WriteBit(info.ScalefacScale);
            _sideInfo.WriteBit(info.Count1TableB);
        }
    }
}
