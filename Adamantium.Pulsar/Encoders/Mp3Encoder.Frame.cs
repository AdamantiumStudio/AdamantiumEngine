using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>A frame of two granules: the masking of each, the middle and the side where they cost less than left and
/// right, the bits shared out - each granule its part of the frame, more from the reservoir where its perceptual entropy
/// asks, and what the reservoir holds past its limit spent - then the side information and the main data.</summary>
internal sealed partial class Mp3Encoder
{
    private const int MostGranuleBits = 4095;
    private const int DecoderBufferBits = 7680;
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
    private readonly int _reservoirLimit;
    private long _padding;

    private Mp3FrameHeader HeaderOf(int bitrateIndex, bool padded, int modeExtension = 0) =>
        Mp3FrameHeader.Create(true, bitrateIndex, _rateIndex, padded, _mode, modeExtension);

    private void EncodeFrame()
    {
        for (var granule = 0; granule < 2; granule++)
        {
            for (var channel = 0; channel < _channels; channel++)
            {
                _entropy[granule * _channels + channel] = _psychoacoustics[channel].Analyze(LinesOf(granule, channel),
                    LayoutOf(_blockType[granule]), AllowedOf(granule, channel));
            }
        }

        var midSide = _channels == 2 && ChooseMidSide();

        // 44.1 kHz frames are a byte longer where the bytes so far fall short of the bitrate's.
        var plain = HeaderOf(_bitrateIndex, false);
        _padding += plain.Samples / 8 * plain.Bitrate % plain.SampleRate;
        var padded = _padding >= plain.SampleRate;
        if (padded)
        {
            _padding -= plain.SampleRate;
        }

        var header = HeaderOf(_bitrateIndex, padded, midSide ? MidSide : 0);
        header.WriteTo(_header);
        var length = header.FrameLength;
        var mainDataBegin = _bitstream.Begin(_header, _sideInfoLength, length);
        var mean = 8 * (length - Mp3FrameHeader.Length - _sideInfoLength) / 2;
        var free = 8 * mainDataBegin;
        var forced = Math.Max(0, free - _reservoirLimit);
        for (var granule = 0; granule < 2; granule++)
        {
            var entropy = 0f;
            for (var channel = 0; channel < _channels; channel++)
            {
                entropy += _entropy[granule * _channels + channel];
            }

            var forcedNow = granule == 0 ? forced / 2 : forced;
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

    private bool ChooseMidSide()
    {
        var leftRight = 0f;
        var midSide = 0f;
        for (var granule = 0; granule < 2; granule++)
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

        for (var granule = 0; granule < 2; granule++)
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
        _sideInfo.Clear();
        _sideInfo.Write(mainDataBegin, 9);
        _sideInfo.Write(0, _channels == 1 ? 5 : 3);
        _sideInfo.Write(0, 4 * _channels);
        foreach (var coded in _granules)
        {
            ref readonly var info = ref coded.Info;
            _sideInfo.Write(info.Part23Length, 12);
            _sideInfo.Write(info.BigValues, 9);
            _sideInfo.Write(info.GlobalGain, 8);
            _sideInfo.Write(info.ScalefacCompress, 4);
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

            _sideInfo.WriteBit(info.Preflag);
            _sideInfo.WriteBit(info.ScalefacScale);
            _sideInfo.WriteBit(info.Count1TableB);
        }
    }
}
