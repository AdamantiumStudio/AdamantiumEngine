using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>Vorbis I in Ogg, of one to eight channels, its bitrate following the sound as
/// <see cref="SoundEncoding.Quality"/> asks or, where <see cref="SoundEncoding.Bitrate"/> is given, held to it on
/// average from a quality its kilobits a channel suggest: bits the file has saved against it over the last second or so
/// let less noise in, bits owed more, and what stays owed or saved moves that level itself over a few seconds. Blocks of
/// 2048 samples overlapping by half, eight of 256 in the place of one where a sharp start is; each a floor 1 curve of
/// the noise its lines hide and their quantized residue, two channels coupled as magnitude and angle. Its codebooks are
/// its own, made from how likely their values are. Long
/// block p is centered at p times 1024, so the first's half before the sound is silence and the sound decodes from its
/// first sample; a packet's granule is its block's center, the last page's cutting the sound to its length. A block is
/// coded once the next has come, whose size its window's right slope follows; the first is always long.</summary>
internal sealed partial class VorbisEncoder : ISoundEncoder
{
    private const int ShortBlock = 256;
    private const int LongBlock = 2048;
    private const int Hop = LongBlock / 2;
    private const int ShortsPerLong = 8;
    private const int FirstShort = Hop / 2 - ShortBlock / 4;
    private const int MostChannels = 8;
    private const double BankSeconds = 1;
    private const float DbPerBank = 15;
    private const float MostShift = 30;
    private const float DriftSeconds = 2;
    private const float KbpsAtQualityNone = 32;
    private const float KbpsPerQuality = 80;

    private readonly Stream _stream;
    private readonly OggPageWriter _pages;
    private readonly int _channels;
    private readonly int[] _inputOf;
    private readonly VorbisBook _valueBook = VorbisFloorEncoder.ValueBook();
    private readonly VorbisBook _patternBook = VorbisFloorEncoder.PatternBook();
    private readonly VorbisResidueBooks _residueBooks = new();
    private readonly VorbisBlockSize _short;
    private readonly VorbisBlockSize _long;
    private readonly VorbisBlockSwitching _switching;
    private readonly float[][] _longWindows;
    private readonly float[] _shortWindow;
    private readonly float[][] _history;
    private readonly float[] _block = new float[LongBlock];
    private readonly float[] _lines = new float[LongBlock / 2];
    private readonly float[] _allowed = new float[LongBlock / 2];
    private readonly float[] _steps = new float[LongBlock / 2];
    private readonly float[] _scale = new float[LongBlock / 2];
    private readonly float[][] _floors;
    private readonly int[][] _quantized;
    private readonly int[] _interleaved;
    private readonly bool[] _used;
    private readonly VorbisBitWriter _bits = new();
    private readonly float _qualityMargin;
    private readonly int _bitrate;
    private readonly double _bankSize;
    private float _margin;
    private long _framesCoded;
    private float _drift;
    private int _buffered;
    private long _hops;
    private long _packets;
    private long _lastCenter;
    private bool _previousShort;
    private bool _currentShort;
    private bool _finished;

    public VorbisEncoder(Stream stream, AudioFormat format, SoundEncoding encoding)
    {
        if (format.Channels > MostChannels)
        {
            stream.Dispose();
            throw new NotSupportedException($"Vorbis is written of one to {MostChannels} channels.");
        }

        _stream = stream;
        Format = format;
        _channels = format.Channels;
        _inputOf = VorbisChannels.SpeakerIndices(_channels);
        _bitrate = Math.Max(0, encoding.Bitrate) * 1000;
        _bankSize = BankSeconds * _bitrate;
        var quality = _bitrate > 0
            ? Math.Clamp((encoding.Bitrate / (float)_channels - KbpsAtQualityNone) / KbpsPerQuality, 0, 1)
            : Math.Clamp(float.IsNaN(encoding.Quality) ? 0.6f : encoding.Quality, 0, 1);
        _qualityMargin = MathF.Pow(10, (4 - 10 * quality) / 10);
        _margin = _qualityMargin;
        var lowpass = 15000 + 5500 * quality;
        var pointStereo = 6000 + 30000 * quality;
        _short = SizeOf(0, ShortBlock, 2, 1, 2, lowpass, pointStereo, 8);
        _long = SizeOf(1, LongBlock, 0.8, 0.5, 4, lowpass, pointStereo, 16);
        _switching = new VorbisBlockSwitching(_channels);
        _longWindows = [WindowOf(false, false), WindowOf(false, true), WindowOf(true, false), WindowOf(true, true)];
        _shortWindow = SlopedWindow(ShortBlock, ShortBlock / 2, ShortBlock / 2);
        _history = [.. Enumerable.Range(0, _channels).Select(_ => new float[3 * Hop])];
        _floors = [.. Enumerable.Range(0, _channels).Select(_ => new float[LongBlock / 2])];
        _quantized = [.. Enumerable.Range(0, _channels).Select(_ => new int[LongBlock / 2])];
        _interleaved = new int[LongBlock / 2 * _channels];
        _used = new bool[_channels];
        _pages = new OggPageWriter(stream, 0x50756C73u ^ (uint)format.SampleRate);
        _pages.Write(Identification(), 0);
        _pages.ClosePage();
        _pages.Write(Comments(encoding.Tags), 0);
        _pages.Write(Setup(), 0);
        _pages.ClosePage();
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

        var frames = samples.Length / _channels;
        for (var frame = 0; frame < frames; frame++)
        {
            for (var channel = 0; channel < _channels; channel++)
            {
                var value = samples[frame * _channels + _inputOf[channel]];
                _history[channel][2 * Hop + _buffered] = float.IsNaN(value) ? 0 : Math.Clamp(value, -1, 1);
            }

            Frames++;
            if (++_buffered == Hop)
            {
                TakeHop();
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
        // Until a packet's samples reach past the last sample: what is left of the sound is silence.
        while (_packets < 2 || _lastCenter < Frames)
        {
            foreach (var history in _history)
            {
                history.AsSpan(2 * Hop + _buffered).Clear();
            }

            TakeHop();
        }

        _pages.Finish();
    }

    public void Dispose()
    {
        _finished = true;
        _stream.Dispose();
    }

    private VorbisBlockSize SizeOf(int mode, int block, double postBarks, double bandBarks, float rise, double lowpass,
        double pointStereo, int partitionLines)
    {
        var lines = block / 2;
        var lineWidth = Format.SampleRate / 2.0 / lines;
        var lowpassLine = (int)Math.Min(lines, lowpass / lineWidth);
        return new VorbisBlockSize
        {
            Mode = mode,
            Lines = lines,
            Lowpass = lowpassLine,
            PointStereo = (int)Math.Min(lowpassLine, pointStereo / lineWidth),
            Transform = new VorbisTransform(block),
            Psychoacoustics = new VorbisPsychoacoustics(lines, lineWidth, bandBarks, rise, _channels),
            Floor = new VorbisFloorEncoder(lines, lineWidth, postBarks, 0, 1, _channels),
            Residue = new VorbisResidueEncoder(lowpassLine * _channels, partitionLines * _channels, 3),
        };
    }

    private void TakeHop()
    {
        // The history holds three hops, the newest last: long block p, now whole, is the last two; the one before it,
        // coded now, the first two.
        _switching.Add(_history, 2 * Hop, Hop);
        var block = _hops++;
        var nextShort = block > 0 && _switching.IsShort(block);
        if (block > 0)
        {
            var center = (block - 1) * Hop;
            if (_currentShort)
            {
                for (var at = 0; at < ShortsPerLong; at++)
                {
                    var start = FirstShort + at * ShortBlock / 2;
                    EncodeBlock(_short, _shortWindow, start, true, true);
                    WritePacket(center - Hop + start + ShortBlock / 2, ShortBlock / 2);
                }
            }
            else
            {
                var window = _longWindows[(_previousShort ? 0 : 2) + (nextShort ? 0 : 1)];
                EncodeBlock(_long, window, 0, !_previousShort, !nextShort);
                WritePacket(center, Hop);
            }
        }

        _previousShort = _currentShort;
        _currentShort = nextShort;
        foreach (var history in _history)
        {
            history.AsSpan(Hop).CopyTo(history);
        }

        _buffered = 0;
    }

    private void WritePacket(long center, int frames)
    {
        _pages.Write(_bits.Bytes, Math.Max(0, Math.Min(center, Frames)));
        _lastCenter = center;
        _packets++;
        _framesCoded += frames;
        if (_bitrate > 0)
        {
            // The bitrate's share of the frames coded less the file so far: saved bits let less noise in, owed more.
            // What stays owed or saved moves the level itself, over a few seconds, so the bank comes back to nothing.
            var bank = (double)_bitrate * _framesCoded / Format.SampleRate - 8.0 * _pages.Length;
            var shift = -DbPerBank * (float)(bank / _bankSize);
            _drift = Math.Clamp(_drift + shift * frames / (DriftSeconds * Format.SampleRate), -MostShift, MostShift);
            _margin = _qualityMargin * MathF.Pow(10, Math.Clamp(_drift + shift, -MostShift, MostShift) / 10);
        }
    }

    private static float[] WindowOf(bool previousLong, bool nextLong) =>
        SlopedWindow(LongBlock, previousLong ? LongBlock / 2 : ShortBlock / 2, nextLong ? LongBlock / 2 : ShortBlock / 2);

    private static float[] SlopedWindow(int size, int leftHalf, int rightHalf)
    {
        // 4.3.1: zero, the slope sin(pi/2 sin^2((i + 1/2) / n pi/2)) up, one, the slope down, zero; each slope
        // centered on its quarter of the block.
        var window = new float[size];
        var leftStart = size / 4 - leftHalf / 2;
        var rightStart = size * 3 / 4 - rightHalf / 2;
        window.AsSpan(leftStart + leftHalf, rightStart - leftStart - leftHalf).Fill(1);
        for (var index = 0; index < leftHalf; index++)
        {
            window[leftStart + index] = SlopeAt(index, leftHalf);
        }

        for (var index = 0; index < rightHalf; index++)
        {
            window[rightStart + index] = SlopeAt(rightHalf - 1 - index, rightHalf);
        }

        return window;
    }

    private static float SlopeAt(int index, int length)
    {
        var slope = Math.Sin((index + 0.5) / length * Math.PI / 2);
        return (float)Math.Sin(Math.PI / 2 * slope * slope);
    }
}
