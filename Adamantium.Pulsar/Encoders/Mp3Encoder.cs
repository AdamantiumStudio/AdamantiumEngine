using System.Buffers.Binary;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>MPEG-1 Layer III at a constant bitrate, one channel or two: the polyphase filter, the transform of long
/// blocks, a masking model, the quantization loops and the bit reservoir. Its first frame says how many frames follow
/// and how much of the start and end the decoder is to drop, so the sound decodes to its own length.</summary>
internal sealed class Mp3Encoder : ISoundEncoder
{
    private const int Granule = Mp3QuantizedGranule.Lines;
    private const int FrameSamples = 2 * Granule;
    private const int Subbands = 32;
    private const int Bands = 22;
    private const int MostGranuleBits = 4095;
    private const int DecoderBufferBits = 7680;
    private const int Delay = 528;
    private const int DecoderDelay = 529;
    private const int TagLength = 36;
    private const int TableOfContents = 100;

    private readonly Stream _stream;
    private readonly long _start;
    private readonly int _channels;
    private readonly int _bitrateIndex;
    private readonly int _rateIndex;
    private readonly int _mode;
    private readonly int _sideInfoLength;
    private readonly Mp3Bands _bands;
    private readonly Mp3Analysis[] _analysis;
    private readonly Mp3Transform[] _transform;
    private readonly Mp3Psychoacoustics[] _psychoacoustics;
    private readonly Mp3Quantizer _quantizer = new();
    private readonly Mp3QuantizedGranule[] _granules;
    private readonly Mp3Bitstream _bitstream;
    private readonly Mp3BitWriter _sideInfo = new(32);
    private readonly Mp3BitWriter _mainData = new(4 * 4096);
    private readonly byte[] _header = new byte[Mp3FrameHeader.Length];
    private readonly byte[] _infoFrame;
    private readonly float[] _input;
    private readonly float[] _samples = new float[FrameSamples];
    private readonly float[] _subbands = new float[FrameSamples];
    private readonly float[] _lines;
    private readonly float[] _allowed;
    private readonly float[] _entropy = new float[2];
    private readonly int _lowpass;
    private readonly int _reservoirLimit;
    private int _buffered;
    private long _frames;
    private long _padding;
    private bool _finished;

    public Mp3Encoder(Stream stream, AudioFormat format, SoundEncoding encoding)
    {
        _rateIndex = Mp3FrameHeader.FirstRateIndexOf(format.SampleRate);
        if (_rateIndex < 0 || format.Channels > 2)
        {
            stream.Dispose();
            throw new NotSupportedException("MP3 is written of one channel or two, at 32, 44.1 or 48 kHz.");
        }

        _stream = stream;
        _start = stream.CanSeek ? stream.Position : 0;
        Format = format;
        _channels = format.Channels;
        _mode = _channels == 1 ? 3 : 0;
        var kilobits = encoding.Bitrate > 0 ? encoding.Bitrate : 96 * _channels;
        _bitrateIndex = Mp3FrameHeader.NearestBitrateIndex(true, kilobits);
        var header = HeaderOf(_bitrateIndex, false);
        _sideInfoLength = header.SideInfoLength;
        _bands = Mp3Tables.BandsOf(header);
        _analysis = [.. Enumerable.Range(0, _channels).Select(_ => new Mp3Analysis())];
        _transform = [.. Enumerable.Range(0, _channels).Select(_ => new Mp3Transform())];
        _psychoacoustics = [.. Enumerable.Range(0, _channels).Select(_ => new Mp3Psychoacoustics(format.SampleRate, _bands))];
        _granules = [.. Enumerable.Range(0, 2 * _channels).Select(_ => new Mp3QuantizedGranule())];
        _lines = new float[Granule * 2 * _channels];
        _allowed = new float[Bands * 2 * _channels];
        _input = new float[FrameSamples * _channels];
        _bitstream = new Mp3Bitstream(stream);
        var lineWidth = format.SampleRate / 2.0 / Granule;
        _lowpass = (int)Math.Min(Granule, LowpassOf(header.Bitrate / 1000 / _channels) / lineWidth);
        _reservoirLimit = Math.Max(0, Math.Min(8 * Mp3Bitstream.Farthest, DecoderBufferBits - 8 * header.FrameLength));
        _infoFrame = InfoFrame();
        stream.Write(_infoFrame);
    }

    public AudioFormat Format { get; }

    public long Frames { get; private set; }

    public void Write(ReadOnlySpan<float> samples)
    {
        if (_finished)
        {
            throw new InvalidOperationException("The file is finished.");
        }

        if (samples.Length % _channels != 0)
        {
            throw new ArgumentException("Samples come in whole frames.", nameof(samples));
        }

        while (!samples.IsEmpty)
        {
            var taken = Math.Min(samples.Length, _input.Length - _buffered);
            samples[..taken].CopyTo(_input.AsSpan(_buffered));
            _buffered += taken;
            Frames += taken / _channels;
            samples = samples[taken..];
            if (_buffered == _input.Length)
            {
                EncodeFrame();
            }
        }
    }

    public void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        // Until the last sample has been through both filter banks, the decoder's too.
        while (_frames * FrameSamples < Frames + Delay + DecoderDelay)
        {
            _input.AsSpan(_buffered).Clear();
            EncodeFrame();
        }

        _bitstream.Finish();
        if (_stream.CanSeek)
        {
            var end = _stream.Position;
            WriteInfo(_infoFrame, end - _start);
            _stream.Position = _start;
            _stream.Write(_infoFrame);
            _stream.Position = end;
        }

        _stream.Flush();
    }

    public void Dispose()
    {
        _finished = true;
        _stream.Dispose();
    }

    private static int LowpassOf(int kilobitsPerChannel) => kilobitsPerChannel switch
    {
        >= 160 => 20000,
        >= 128 => 19500,
        >= 96 => 18500,
        >= 80 => 17500,
        >= 64 => 16500,
        >= 56 => 15500,
        >= 48 => 14500,
        >= 40 => 13000,
        >= 32 => 11000,
        _ => 8000,
    };

    private Mp3FrameHeader HeaderOf(int bitrateIndex, bool padded) =>
        Mp3FrameHeader.Create(true, bitrateIndex, _rateIndex, padded, _mode, 0);

    private void EncodeFrame()
    {
        _buffered = 0;
        // 44.1 kHz frames are a byte longer where the bytes so far fall short of the bitrate's.
        var plain = HeaderOf(_bitrateIndex, false);
        _padding += plain.Samples / 8 * plain.Bitrate % plain.SampleRate;
        var padded = _padding >= plain.SampleRate;
        if (padded)
        {
            _padding -= plain.SampleRate;
        }

        var header = HeaderOf(_bitrateIndex, padded);
        header.WriteTo(_header);
        var length = header.FrameLength;
        var mainDataBegin = _bitstream.Begin(_header, _sideInfoLength, length);
        var mean = 8 * (length - Mp3FrameHeader.Length - _sideInfoLength) / 2;
        var free = 8 * mainDataBegin;
        for (var channel = 0; channel < _channels; channel++)
        {
            Analyze(channel);
        }

        // What the reservoir holds past its limit is spent now, or stuffed.
        var forced = Math.Max(0, free - _reservoirLimit);
        for (var granule = 0; granule < 2; granule++)
        {
            var entropy = 0f;
            for (var channel = 0; channel < _channels; channel++)
            {
                entropy += _entropy[channel] = Entropy(granule, channel);
            }

            var forcedNow = granule == 0 ? forced / 2 : forced;
            forced -= forcedNow;
            var wanted = Math.Max(0, (int)entropy - mean);
            var drawn = Math.Min(free, Math.Min(wanted, free * 3 / 5) + forcedNow);
            var bits = Math.Min(mean + drawn, MostGranuleBits * _channels);
            var spent = 0;
            for (var channel = 0; channel < _channels; channel++)
            {
                var share = entropy > 0 ? _entropy[channel] / entropy : 1f / _channels;
                var channelBits = channel == _channels - 1
                    ? bits - spent
                    : (int)(bits * Math.Clamp(share, 0.25f, 0.75f));
                var coded = _granules[granule * _channels + channel];
                Quantize(granule, channel, Math.Min(channelBits, MostGranuleBits), coded);
                spent += coded.Info.Part23Length;
            }

            free += mean - spent;
        }

        WriteSideInfo(mainDataBegin);
        _bitstream.SetSideInfo(_sideInfo.Bytes);
        _mainData.Clear();
        foreach (var coded in _granules)
        {
            coded.WriteMainData(_mainData, _bands);
        }

        _bitstream.Write(_mainData.Bytes);
        _frames++;
    }

    private void Analyze(int channel)
    {
        for (var at = 0; at < FrameSamples; at++)
        {
            var sample = _input[at * _channels + channel];
            _samples[at] = float.IsNaN(sample) ? 0 : Math.Clamp(sample, -1, 1);
        }

        var analysis = _analysis[channel];
        for (var time = 0; time < FrameSamples / Subbands; time++)
        {
            analysis.Analyze(_samples.AsSpan(time * Subbands, Subbands), _subbands.AsSpan(time * Subbands, Subbands));
        }

        for (var granule = 0; granule < 2; granule++)
        {
            var lines = LinesOf(granule, channel);
            _transform[channel].Transform(_subbands.AsSpan(granule * Granule, Granule), 0, lines);
            lines[_lowpass..].Clear();
        }
    }

    private Span<float> LinesOf(int granule, int channel) =>
        _lines.AsSpan((granule * _channels + channel) * Granule, Granule);

    private Span<float> AllowedOf(int granule, int channel) =>
        _allowed.AsSpan((granule * _channels + channel) * Bands, Bands);

    private float Entropy(int granule, int channel) =>
        _psychoacoustics[channel].Analyze(LinesOf(granule, channel), AllowedOf(granule, channel));

    private void Quantize(int granule, int channel, int bits, Mp3QuantizedGranule coded) =>
        _quantizer.Quantize(LinesOf(granule, channel), AllowedOf(granule, channel), _bands, bits, coded);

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
            _sideInfo.WriteBit(false);
            _sideInfo.Write(info.Table0, 5);
            _sideInfo.Write(info.Table1, 5);
            _sideInfo.Write(info.Table2, 5);
            _sideInfo.Write(info.Region0Count, 4);
            _sideInfo.Write(info.Region1Count, 3);
            _sideInfo.WriteBit(info.Preflag);
            _sideInfo.WriteBit(info.ScalefacScale);
            _sideInfo.WriteBit(info.Count1TableB);
        }
    }

    private byte[] InfoFrame()
    {
        var tagAt = Mp3FrameHeader.Length + _sideInfoLength;
        var needed = tagAt + 8 + (_stream.CanSeek ? 8 + TableOfContents : 0) + TagLength;
        var index = 1;
        while (HeaderOf(index, false).FrameLength < needed)
        {
            index++;
        }

        var frame = new byte[HeaderOf(index, false).FrameLength];
        HeaderOf(index, false).WriteTo(frame);
        WriteInfo(frame, 0);
        return frame;
    }

    private void WriteInfo(byte[] frame, long bytes)
    {
        // "Info", then - where the stream seeks - the frames, the bytes and where each hundredth begins.
        var tag = frame.AsSpan(Mp3FrameHeader.Length + _sideInfoLength);
        var seeks = _stream.CanSeek;
        "Info"u8.CopyTo(tag);
        BinaryPrimitives.WriteUInt32BigEndian(tag[4..], seeks ? 7u : 0u);
        var at = 8;
        if (seeks)
        {
            BinaryPrimitives.WriteUInt32BigEndian(tag[at..], (uint)_frames);
            BinaryPrimitives.WriteUInt32BigEndian(tag[(at + 4)..], (uint)bytes);
            for (var hundredth = 0; hundredth < TableOfContents; hundredth++)
            {
                tag[at + 8 + hundredth] = (byte)(hundredth * 256 / TableOfContents);
            }

            at += 8 + TableOfContents;
        }

        // The coder's name, how it coded, its lowpass and bitrate, then the samples the decoder drops at the start and
        // at the end, 12 bits each, and the bytes of the file.
        var coder = tag.Slice(at, TagLength);
        coder.Clear();
        "Pulsar"u8.CopyTo(coder);
        coder[9] = 1;
        coder[10] = (byte)Math.Min(255, _lowpass * Format.SampleRate / 2 / Granule / 100);
        coder[20] = (byte)Math.Min(255, HeaderOf(_bitrateIndex, false).Bitrate / 1000);
        var padding = _finished ? (int)Math.Clamp(_frames * FrameSamples - Delay - Frames, 0, 4095) : 0;
        coder[21] = Delay >> 4;
        coder[22] = (byte)((Delay & 15) << 4 | padding >> 8);
        coder[23] = (byte)padding;
        BinaryPrimitives.WriteUInt32BigEndian(coder[28..], (uint)bytes);
    }
}
