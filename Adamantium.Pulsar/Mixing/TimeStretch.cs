namespace Adamantium.Pulsar.Mixing;

/// <summary>
/// Plays a voice faster or slower at its own pitch, by waveform-similarity overlap-add (WSOLA): pieces of its sound, read
/// at its pitch, laid half over one another - each taken near where the speed puts it, where it best goes on from the one
/// before, so no period is cut. What it reads ahead is counted back from where the voice is said to be. Made off the
/// output's thread for a voice's slot, of as many channels as its sound, and reused by the slot's voices; allocates
/// nothing once made.
/// </summary>
internal sealed class TimeStretch
{
    public const float LeastSpeed = 0.25f;
    public const float MostSpeed = 4;

    // 40 ms at the mixer's rate: long enough to hold a low voice's periods, short enough not to be heard as an echo.
    private const int Piece = 1920;
    private const int Hop = Piece / 2;
    // 10 ms each way: where a piece may be taken from, around where the speed puts it.
    private const int Search = 480;
    // The coarse search compares every fourth frame at every fourth place; the fine one each, around the best.
    private const int Coarse = 4;
    // Read ahead at most: the pieces searched among, and the one that goes on from the last.
    private const int Capacity = 2 * Search + (int)(Hop * MostSpeed) + 2 * Piece;
    // A stream's frames read with the one at a place, after it: they are not read until written.
    private const int StreamMargin = 2;

    // Periodic Hann: a piece and the next, half over it, add up to one.
    private static readonly float[] Window = HannOf(Piece);

    private readonly float[] _input;
    private readonly float[] _mono = new float[Capacity];
    private readonly float[] _overlap;
    private readonly float[] _ready;
    // Of the sound played now.
    private int _channels;
    // The frames read, from the first: those before the last piece's continuation are let go of.
    private int _held;
    // Where the sound ended among them, once it did.
    private bool _hasEnded;
    private int _end;
    // Where the speed puts the next piece, and where the last was taken - before the first frame held, once the frames
    // before its continuation are let go of.
    private double _next;
    private int _previous;
    private bool _hasPiece;
    // Where the speed put the last piece: what is heard goes on from there as fast as it plays, though each piece is
    // heard at the pace it was read.
    private double _pieceAt;
    // The last piece's second half is played out past the end.
    private bool _isPlayedOut;
    // A stream was not read as far as a piece needs.
    private bool _isStarved;
    // The frames ready to be heard, and how many of them were.
    private int _readyFrames;
    private int _readyAt;

    public TimeStretch(int channels)
    {
        Channels = channels;
        _input = new float[Capacity * channels];
        _overlap = new float[Hop * channels];
        _ready = new float[Hop * channels];
    }

    /// <summary>The most channels of a sound it plays.</summary>
    public int Channels { get; }

    /// <summary>How fast it plays: 2 is twice as fast, at the same pitch.</summary>
    public float Speed { get; set; } = 1;

    /// <summary>The frames read ahead and not heard yet, at the mixer's rate.</summary>
    public int Behind => Math.Max(0, (_hasEnded ? _end : _held) - HeardAt);

    // Among the frames held, the one heard next.
    private int HeardAt => (int)(_hasPiece ? _pieceAt + _readyAt * (double)Speed : _next);

    /// <summary>Begins anew: for a voice just played, or one played at a speed for the first time.</summary>
    public void Reset(int channels)
    {
        _channels = channels;
        _held = 0;
        _hasEnded = false;
        _end = 0;
        _next = 0;
        _previous = 0;
        _hasPiece = false;
        _isPlayedOut = false;
        _isStarved = false;
        _readyFrames = 0;
        _readyAt = 0;
    }

    /// <summary>Goes on by <paramref name="frames"/> unread, as fast as it plays, from what is heard: what was read ahead
    /// first, then the voice itself. False where the sound ended. A stream stopped short of them, with more to come, is
    /// <paramref name="starved"/>.</summary>
    public bool Skip(ref Voice voice, long step, int frames, out bool starved)
    {
        starved = false;
        var to = HeardAt + frames * (double)Speed;
        _readyFrames = _readyAt = 0;
        _hasPiece = false;
        if (_hasEnded)
        {
            _next = to;
            return to < _end;
        }

        if (to <= _held)
        {
            _next = to;
            LetGo((int)to);
            return true;
        }

        // Past all that was read: on through the voice, the rest of a frame carried over.
        var past = to - _held;
        var whole = (int)past;
        LetGo(_held);
        _next = past - whole;
        return voice.Stream == null
            ? SoundReader.Skip(ref voice, step, whole)
            : StreamReader.Skip(ref voice, step, whole, out starved);
    }

    /// <summary>Fills <paramref name="samples"/> and returns how many frames there were, fewer where the sound ended.
    /// Where a stream was not read so far, the rest is silence, and <paramref name="starved"/> - as the stream's own
    /// reader does.</summary>
    public int Read(ref Voice voice, long step, Span<float> samples, out bool starved)
    {
        var channels = _channels;
        var frames = samples.Length / channels;
        var done = 0;
        _isStarved = false;
        while (done < frames)
        {
            if (_readyAt == _readyFrames && !TakePiece(ref voice, step))
            {
                break;
            }

            var count = Math.Min(frames - done, _readyFrames - _readyAt);
            _ready.AsSpan(_readyAt * channels, count * channels).CopyTo(samples[(done * channels)..]);
            _readyAt += count;
            done += count;
        }

        starved = _isStarved;
        if (!starved)
        {
            return done;
        }

        samples[(done * channels)..].Clear();
        return frames;
    }

    // The next piece laid over the last: its first half ready to be heard, its second saved for the next. Past the end of
    // the sound, the last piece's second half played out. False where nothing more is heard, or the stream has not
    // come so far.
    private bool TakePiece(ref Voice voice, long step)
    {
        var near = (int)Math.Round(_next);
        if (_hasEnded && near >= _end)
        {
            return PlayOut();
        }

        var isFirst = !_hasPiece;
        var wanted = isFirst ? near + Piece : Math.Max(near + Search, _previous + Hop) + Piece;
        if (!Fill(ref voice, step, wanted))
        {
            _isStarved = true;
            return false;
        }

        var start = isFirst ? near : BestStart(near);
        var channels = _channels;
        for (var frame = 0; frame < Hop; frame++)
        {
            var at = (start + frame) * channels;
            var then = (start + Hop + frame) * channels;
            for (var channel = 0; channel < channels; channel++)
            {
                var sample = frame * channels + channel;
                // The first is heard as it is: nothing before it to lay it over.
                _ready[sample] = isFirst
                    ? _input[at + channel]
                    : _overlap[sample] + _input[at + channel] * Window[frame];
                _overlap[sample] = _input[then + channel] * Window[Hop + frame];
            }
        }

        // Past the end, the silence it was read with: what is laid over it fades out.
        _readyAt = 0;
        _readyFrames = Hop;
        _previous = start;
        _hasPiece = true;
        _pieceAt = _next;
        _next += Hop * (double)Speed;
        LetGo(Math.Min(_previous + Hop, (int)_next - Search));
        return true;
    }

    // The last piece's second half, fading out, to its last sound: once.
    private bool PlayOut()
    {
        if (_isPlayedOut || !_hasPiece)
        {
            return false;
        }

        _isPlayedOut = true;
        var sounding = Hop * _channels;
        while (sounding > 0 && _overlap[sounding - 1] == 0)
        {
            sounding--;
        }

        _readyFrames = (sounding + _channels - 1) / _channels;
        _readyAt = 0;
        _overlap.AsSpan(0, _readyFrames * _channels).CopyTo(_ready);
        return _readyFrames > 0;
    }

    // Reads the voice on until <paramref name="frames"/> are held, silence past its end; false where a stream has not
    // come so far yet - what there is of it is held, and none of the silence its reader would give for the rest.
    private bool Fill(ref Voice voice, long step, int frames)
    {
        var channels = _channels;
        frames = Math.Min(frames, Capacity);
        while (_held < frames && !_hasEnded)
        {
            var wanted = frames - _held;
            var stream = voice.Stream;
            var isShort = stream != null && !stream.HasAll && ReadableOf(voice, step) < wanted;
            if (isShort)
            {
                wanted = ReadableOf(voice, step);
            }

            var span = _input.AsSpan(_held * channels, wanted * channels);
            var got = stream == null ? SoundReader.Read(ref voice, step, span) : StreamReader.Read(ref voice, step, span, out _);
            _held += got;
            if (isShort)
            {
                return false;
            }

            if (got < wanted)
            {
                _hasEnded = true;
                _end = _held;
            }
        }

        if (_held < frames)
        {
            _input.AsSpan(_held * channels, (frames - _held) * channels).Clear();
            _held = frames;
        }

        return true;
    }

    // Of a stream not all written, the frames of the mixer it can be read for now.
    private static int ReadableOf(in Voice voice, long step)
    {
        var stream = voice.Stream;
        var readable = (stream.Written - stream.Read - StreamMargin) << 32;
        return readable <= voice.Position ? 0 : (int)Math.Min(Capacity, (readable - voice.Position + step - 1) / step);
    }

    // Of the places within the search around <paramref name="near"/>, the one whose sound best goes on from the last
    // piece: whose first half is most like what followed the last piece's first half. Searched coarsely, then finely
    // around the best; the place the speed puts it at stays where others are no better, as at speed 1.
    private int BestStart(int near)
    {
        var channels = _channels;
        for (var frame = 0; frame < _held; frame++)
        {
            var sum = 0f;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += _input[frame * channels + channel];
            }

            _mono[frame] = sum;
        }

        var follows = _previous + Hop;
        var lowest = Math.Max(0, near - Search);
        var highest = Math.Min(near + Search, _held - Piece);
        var best = Math.Clamp(near, lowest, highest);
        var bestLikeness = Likeness(follows, best, Coarse);
        for (var start = lowest; start <= highest; start += Coarse)
        {
            var likeness = Likeness(follows, start, Coarse);
            if (likeness > bestLikeness)
            {
                best = start;
                bestLikeness = likeness;
            }
        }

        var coarse = best;
        bestLikeness = Likeness(follows, best, 1);
        for (var start = Math.Max(lowest, coarse - Coarse + 1); start <= Math.Min(highest, coarse + Coarse - 1); start++)
        {
            var likeness = Likeness(follows, start, 1);
            if (likeness > bestLikeness)
            {
                best = start;
                bestLikeness = likeness;
            }
        }

        return best;
    }

    // How alike half a piece at <paramref name="start"/> is to half a piece at <paramref name="follows"/>, every
    // <paramref name="every"/> frame: their correlation, over the candidate's loudness.
    private float Likeness(int follows, int start, int every)
    {
        float correlation = 0;
        float energy = 0;
        for (var frame = 0; frame < Hop; frame += every)
        {
            var sample = _mono[start + frame];
            correlation += _mono[follows + frame] * sample;
            energy += sample * sample;
        }

        return correlation / MathF.Sqrt(energy + 1e-9f);
    }

    // Lets go of the frames before <paramref name="first"/>: none is taken from any more.
    private void LetGo(int first)
    {
        var gone = Math.Clamp(first, 0, _held);
        if (gone == 0)
        {
            return;
        }

        var channels = _channels;
        _input.AsSpan(gone * channels, (_held - gone) * channels).CopyTo(_input);
        _held -= gone;
        _previous -= gone;
        _pieceAt -= gone;
        _next -= gone;
        _end -= gone;
    }

    private static float[] HannOf(int length)
    {
        var window = new float[length];
        for (var index = 0; index < length; index++)
        {
            window[index] = (float)(0.5 - 0.5 * Math.Cos(Math.Tau * index / length));
        }

        return window;
    }
}
