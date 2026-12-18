using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>Layer III of one channel or two at every rate MP3 has - MPEG-1, the lower rates of MPEG-2 and 2.5, of one
/// granule a frame - at a constant bitrate or one following the sound: the polyphase filter, long and short blocks, a
/// masking model, the middle and the side where they cost less, the quantization loops and the bit reservoir. It is
/// behind the sound by the filter banks and by the granule the block switching waits for. Its first frame says how many
/// frames follow and how much of the start and end the decoder is to drop, so the sound decodes to its own length.
/// </summary>
internal sealed partial class Mp3Encoder : ISoundEncoder
{
    private const int Granule = Mp3QuantizedGranule.Lines;
    private const int MostGranules = 2;
    private const int Subbands = 32;
    private const int MostBands = 39;
    private const int Delay = 528 + Granule;
    private const int DecoderDelay = 529;

    private readonly Stream _stream;
    private readonly long _start;
    private readonly int _channels;
    private readonly int _bitrateIndex;
    private readonly int _rateIndex;
    private readonly int _version;
    private readonly int _granulesPerFrame;
    private readonly int _mode;
    private readonly int _sideInfoLength;
    private readonly Mp3Layout _longLayout;
    private readonly Mp3Layout _shortLayout;
    private readonly Mp3Analysis[] _analysis;
    private readonly Mp3Transform[] _transform;
    private readonly Mp3Psychoacoustics[] _psychoacoustics;
    private readonly Mp3BlockSwitching _switching = new();
    private readonly Mp3Quantizer _quantizer = new();
    private readonly Mp3QuantizedGranule[] _granules;
    private readonly Mp3Bitstream _bitstream;
    private readonly float[] _input;
    private readonly float[] _samples = new float[Granule];
    private readonly float[][] _held;
    private readonly float[][] _newest;
    private readonly float[] _lines;
    private readonly float[] _allowed;
    private readonly int[] _blockType = new int[MostGranules];
    private readonly int _lowpass;
    private readonly bool _variable;
    private readonly float _margin;
    private int _buffered;
    private int _ready;
    private long _frames;
    private bool _finished;

    public Mp3Encoder(Stream stream, AudioFormat format, SoundEncoding encoding)
    {
        if (!Mp3FrameHeader.TryFindRate(format.SampleRate, out _version, out _rateIndex) || format.Channels > 2)
        {
            stream.Dispose();
            throw new NotSupportedException("MP3 is written of one channel or two, at 8 to 48 kHz as MPEG has them.");
        }

        _stream = stream;
        if (!encoding.Tags.IsEmpty)
        {
            Id3TagWriter.Write(stream, encoding.Tags);
        }

        _start = stream.CanSeek ? stream.Position : 0;
        Format = format;
        _channels = format.Channels;
        _mode = _channels == 1 ? 3 : 1;
        _variable = encoding.Bitrate <= 0;
        var quality = Math.Clamp(float.IsNaN(encoding.Quality) ? 0.6f : encoding.Quality, 0, 1);
        _margin = MathF.Pow(10, (4 - 10 * quality) / 10);
        var isFirst = _version == 3;
        _granulesPerFrame = isFirst ? 2 : 1;
        _bitrateIndex = Mp3FrameHeader.NearestBitrateIndex(isFirst, _variable ? 64 : encoding.Bitrate);
        var header = HeaderOf(_bitrateIndex, false);
        _sideInfoLength = header.SideInfoLength;
        var bands = Mp3Tables.BandsOf(header);
        _longLayout = new Mp3Layout(bands, false, isFirst);
        _shortLayout = new Mp3Layout(bands, true, isFirst);
        _analysis = [.. Enumerable.Range(0, _channels).Select(_ => new Mp3Analysis())];
        _transform = [.. Enumerable.Range(0, _channels).Select(_ => new Mp3Transform(bands))];
        _psychoacoustics = [.. Enumerable.Range(0, _channels).Select(_ => new Mp3Psychoacoustics(format.SampleRate, bands))];
        _granules = [.. Enumerable.Range(0, _granulesPerFrame * _channels).Select(_ => new Mp3QuantizedGranule())];
        _held = [.. Enumerable.Range(0, _channels).Select(_ => new float[Granule])];
        _newest = [.. Enumerable.Range(0, _channels).Select(_ => new float[Granule])];
        _lines = new float[Granule * MostGranules * _channels];
        _allowed = new float[MostBands * MostGranules * _channels];
        _input = new float[Granule * _channels];
        _bitstream = new Mp3Bitstream(stream, isFirst ? 511 : 255);
        var lowpass = _variable ? 15000 + 5500 * quality : LowpassOf(header.Bitrate / 1000 / _channels);
        _lowpass = (int)Math.Min(Granule, lowpass / (format.SampleRate / 2.0 / Granule));
        _reservoirLimit = Math.Max(0, Math.Min(8 * _bitstream.Farthest, DecoderBufferBits - 8 * header.FrameLength));
        _infoFrame = InfoFrame();
        stream.Write(_infoFrame);
    }

    public AudioFormat Format { get; }

    public long Frames { get; private set; }

    private int FrameSamples => _granulesPerFrame * Granule;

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
                TakeGranule();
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
            TakeGranule();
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
        >= 24 => 8000,
        >= 16 => 5500,
        _ => 3000,
    };

    private Mp3Layout LayoutOf(int blockType) => blockType == 2 ? _shortLayout : _longLayout;

    private Span<float> LinesOf(int granule, int channel) =>
        _lines.AsSpan((granule * _channels + channel) * Granule, Granule);

    private Span<float> AllowedOf(int granule, int channel) =>
        _allowed.AsSpan((granule * _channels + channel) * MostBands, MostBands);

    private void TakeGranule()
    {
        _buffered = 0;
        for (var channel = 0; channel < _channels; channel++)
        {
            for (var at = 0; at < Granule; at++)
            {
                var sample = _input[at * _channels + channel];
                _samples[at] = float.IsNaN(sample) ? 0 : Math.Clamp(sample, -1, 1);
            }

            var newest = _newest[channel];
            for (var time = 0; time < Granule / Subbands; time++)
            {
                _analysis[channel].Analyze(_samples.AsSpan(time * Subbands, Subbands), newest.AsSpan(time * Subbands, Subbands));
            }

            _switching.Add(newest);
        }

        // The granule held back is decided now the newest is known, and the newest is held back in its place.
        var blockType = _switching.Decide();
        var layout = LayoutOf(blockType);
        for (var channel = 0; channel < _channels; channel++)
        {
            var lines = LinesOf(_ready, channel);
            _transform[channel].Transform(_held[channel], blockType, lines);
            ApplyLowpass(lines, layout);
            (_held[channel], _newest[channel]) = (_newest[channel], _held[channel]);
        }

        _blockType[_ready++] = blockType;
        if (_ready == _granulesPerFrame)
        {
            _ready = 0;
            EncodeFrame();
        }
    }

    private void ApplyLowpass(Span<float> lines, Mp3Layout layout)
    {
        if (!layout.IsShort)
        {
            lines[_lowpass..].Clear();
            return;
        }

        var shortLowpass = _lowpass / 3;
        var bands = layout.Source.Short;
        for (var band = 0; band < 13; band++)
        {
            var width = bands[band + 1] - bands[band];
            var from = Math.Clamp(shortLowpass - bands[band], 0, width);
            for (var window = 0; window < 3; window++)
            {
                lines.Slice(bands[band] * 3 + window * width + from, width - from).Clear();
            }
        }
    }
}
