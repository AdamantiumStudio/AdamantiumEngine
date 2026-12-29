using System.Diagnostics;

namespace Adamantium.Pulsar.Live;

/// <summary>A station's sound, connected to, read and decoded by itself, as it comes, into samples a voice takes as it
/// plays: the engine's streamer never waits for the network, and no thread does. Dropped, it connects again - as many
/// times as <see cref="Waits"/> has waits, after each - while the samples it has play on; one that will not come back
/// ends it, with the reason. What it tells of, it tells on whichever thread it goes on.</summary>
internal sealed class LiveFeed : IDisposable
{
    /// <summary>A power of two: 5.5 s at 48 kHz, so a short drop is not heard.</summary>
    public const int Capacity = 1 << 18;

    private const int ChunkFrames = 4096;
    private static readonly TimeSpan[] DefaultWaits =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(4)];
    private static readonly TimeSpan ReadyAfter = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RoomWait = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan LongestRun = TimeSpan.FromMilliseconds(8);

    private readonly Uri _address;
    private readonly CancellationTokenSource _cancellation = new();
    private float[] _samples;
    private long _written;
    private long _read;
    private int _readyFrames;
    private bool _hasEnded;
    private int _problem;
    private string _problemDetail;
    private int _reconnecting;
    private bool _hasNoTitles;
    // The frames the connection now gave.
    private long _cameThisConnection;

    /// <param name="address">The station's stream, over http or https.</param>
    /// <param name="waits">Before each connection again, after a drop; the default's are 1, 2 and 4 s, five in all.
    /// </param>
    public LiveFeed(Uri address, IReadOnlyList<TimeSpan> waits = null)
    {
        _address = address;
        Waits = waits ?? DefaultWaits;
    }

    /// <summary>Its sound's format is known - it connected, and its first frame was found.</summary>
    public event Action<LiveFeed> Began;

    /// <summary>The stream says another title.</summary>
    public event Action<LiveFeed, string> TitleChanged;

    /// <summary>It will not come back - <see cref="Problem"/> says why - and plays the samples it has to their end.
    /// </summary>
    public event Action<LiveFeed> Ended;

    /// <summary>It dropped and is connecting again, or came back: <see cref="Reconnecting"/> changed.</summary>
    public event Action<LiveFeed> ReconnectingChanged;

    /// <summary>How many times a feed of the default waits connects again.</summary>
    public static int DefaultTries => DefaultWaits.Length;

    public IReadOnlyList<TimeSpan> Waits { get; }

    /// <summary>Known once it <see cref="Began"/>.</summary>
    public AudioFormat Format { get; private set; }

    public string Codec { get; private set; }

    /// <summary>As the station says it; null where it does not.</summary>
    public string Station { get; private set; }

    /// <summary>Bits a second, as the station says it; 0 where it does not.</summary>
    public int Bitrate { get; private set; }

    /// <summary>No more samples come than those it has.</summary>
    public bool HasEnded => Volatile.Read(ref _hasEnded);

    /// <summary>Why it ended; none while it goes on, or where it was disposed.</summary>
    public AudioPlaybackProblem Problem => (AudioPlaybackProblem)Volatile.Read(ref _problem);

    /// <summary>What failed, as the network or the decoder said it: for a log, not for people.</summary>
    public string ProblemDetail => Volatile.Read(ref _problemDetail);

    /// <summary>Dropped, the try of connecting again it is at, from 1 to as many as <see cref="Waits"/> has; 0 while
    /// connected, or connecting the first time.</summary>
    public int Reconnecting => Volatile.Read(ref _reconnecting);

    /// <summary>The frames it decoded, all of them.</summary>
    public long Written => Volatile.Read(ref _written);

    /// <summary>The frames a voice took of them.</summary>
    public long Taken => Volatile.Read(ref _read);

    /// <summary>It has enough to begin playing without a gap, or ended.</summary>
    public bool IsReady => HasEnded ||
        (Volatile.Read(ref _readyFrames) is > 0 and var ready && Volatile.Read(ref _written) - Volatile.Read(ref _read) >= ready);

    /// <summary>Begins connecting, once those told of it listen: elsewhere, not in the one that starts it.</summary>
    public void Start()
    {
        var token = _cancellation.Token;
        Task.Run(() => ReadAllAsync(token), token);
    }

    /// <summary>The frames it has that were not taken, as many as fit; how many. Of the voice's thread, which waits for
    /// nothing.</summary>
    public int Take(Span<float> samples)
    {
        var buffer = Volatile.Read(ref _samples);
        if (buffer == null)
        {
            return 0;
        }

        var channels = Format.Channels;
        var read = Volatile.Read(ref _read);
        var frames = (int)Math.Min(samples.Length / channels, Volatile.Read(ref _written) - read);
        for (var done = 0; done < frames;)
        {
            var at = (int)((read + done) & Capacity - 1);
            var run = Math.Min(frames - done, Capacity - at);
            buffer.AsSpan(at * channels, run * channels).CopyTo(samples[(done * channels)..]);
            done += run;
        }

        Volatile.Write(ref _read, read + frames);
        return frames;
    }

    /// <summary>Stops connecting and reading; the connection is let go after, not waited for - one that tells of it may
    /// be waiting for the one that disposes it. Told nothing more.</summary>
    public void Dispose()
    {
        Began = null;
        TitleChanged = null;
        Ended = null;
        ReconnectingChanged = null;
        // What goes on by it goes on elsewhere, not in the one that disposes it.
        _cancellation.CancelAsync();
    }

    // Connects, reads, connects again after a drop, until it is disposed or will not come back.
    private async Task ReadAllAsync(CancellationToken token)
    {
        var tries = 0;
        var problem = AudioPlaybackProblem.None;
        var detail = (string)null;
        while (!token.IsCancellationRequested)
        {
            _cameThisConnection = 0;
            try
            {
                using var connection = await LiveConnection
                    .OpenAsync(_address, _hasNoTitles ? null : SayTitle, token).ConfigureAwait(false);
                // On a page asking for them is a try of its own, not made at every connection again.
                _hasNoTitles = OperatingSystem.IsBrowser() && !connection.SaysTitles;
                using var decoder = await LiveDecoder.OpenAsync(connection.Sound, token).ConfigureAwait(false);
                if (!Begin(decoder, connection))
                {
                    problem = AudioPlaybackProblem.FormatChanged;
                    detail = "The station's sound is of another format now.";
                    break;
                }

                await ReadOnAsync(decoder, token).ConfigureAwait(false);
                problem = AudioPlaybackProblem.Lost;
                detail = "The station stopped sending.";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // Whatever it was - the network, damage a decoder could not take - it is a drop, and takes no
                // application down.
                detail = e is OperationCanceledException ? "The station did not answer." : e.Message;
                problem = Format != default ? AudioPlaybackProblem.Lost : e switch
                {
                    StationRefusedException refused => refused.Problem,
                    InvalidDataException => AudioPlaybackProblem.NotSound,
                    _ => AudioPlaybackProblem.Unreachable,
                };
                if (e is InvalidDataException or StationRefusedException && Format == default)
                {
                    // What it sends is no sound that plays: connecting again sends the same.
                    break;
                }
            }

            // It came back, as long as it plays on before it is ready: the next drop has all its tries. One that
            // answers and closes again and again is not back.
            if (_readyFrames > 0 && _cameThisConnection >= _readyFrames)
            {
                tries = 0;
            }

            if (token.IsCancellationRequested || tries == Waits.Count)
            {
                break;
            }

            // Once it played, a drop is said: what it has plays on meanwhile.
            if (Format != default)
            {
                SetReconnecting(tries + 1);
            }

            if (!await TryWaitAsync(Waits[tries++], token).ConfigureAwait(false))
            {
                return;
            }
        }

        if (!token.IsCancellationRequested)
        {
            End(problem, detail);
        }
    }

    private static async Task<bool> TryWaitAsync(TimeSpan time, CancellationToken token)
    {
        await Task.Delay(time, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return !token.IsCancellationRequested;
    }

    // The try it gave up at stays said while what came plays out, until its player says the problem.
    private void End(AudioPlaybackProblem problem, string detail)
    {
        Volatile.Write(ref _problem, (int)problem);
        Volatile.Write(ref _problemDetail, detail);
        Volatile.Write(ref _hasEnded, true);
        Say(() => Ended?.Invoke(this));
    }

    private static void Say(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception e)
        {
            // What one told of it does is its own: it does not end the feed.
            Trace.TraceError("What was told of a station failed: {0}", e);
        }
    }

    private void SayTitle(string title) => Say(() => TitleChanged?.Invoke(this, title));

    private void SetReconnecting(int attempt)
    {
        if (Interlocked.Exchange(ref _reconnecting, attempt) != attempt)
        {
            Say(() => ReconnectingChanged?.Invoke(this));
        }
    }

    // The first connection says the format; one again must say the same, as the voice plays on in it.
    private bool Begin(LiveDecoder decoder, LiveConnection connection)
    {
        if (Format == default)
        {
            Format = decoder.Format;
            Codec = decoder.Codec;
            Station = connection.Station;
            Bitrate = connection.Bitrate;
            Volatile.Write(ref _readyFrames, (int)Math.Min(Format.FramesIn(ReadyAfter), Capacity / 2));
            Volatile.Write(ref _samples, new float[Capacity * Format.Channels]);
            Say(() => Began?.Invoke(this));
            return true;
        }

        return decoder.Format == Format && decoder.Codec == Codec;
    }

    // "Artist - Title", as ICY's titles are; the one where the other is not said.
    private static string TitleOf(SoundTags tags) => (tags.Artist, tags.Title) switch
    {
        ({ Length: > 0 } artist, { Length: > 0 } title) => $"{artist} - {title}",
        (_, { Length: > 0 } title) => title,
        ({ Length: > 0 } artist, _) => artist,
        _ => null,
    };

    // Decodes what comes into the samples, waiting for room as they are taken, until the stream ends.
    private async Task ReadOnAsync(LiveDecoder decoder, CancellationToken token)
    {
        var channels = Format.Channels;
        var chunk = new float[ChunkFrames * channels];
        var tags = default(SoundTags);
        var run = Stopwatch.StartNew();
        while (!token.IsCancellationRequested)
        {
            // An Ogg station says the song in the tags of each link of its chain, where others say it by ICY.
            if (decoder.Tags != tags)
            {
                tags = decoder.Tags;
                if (TitleOf(tags) is { } title)
                {
                    SayTitle(title);
                }
            }

            while (Capacity - (_written - Volatile.Read(ref _read)) < ChunkFrames)
            {
                if (!await TryWaitAsync(RoomWait, token).ConfigureAwait(false))
                {
                    return;
                }

                run.Restart();
            }

            // A page has one thread: decoding that has gone on for long lets others have it.
            if (OperatingSystem.IsBrowser() && run.Elapsed > LongestRun)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                run.Restart();
            }

            var reading = decoder.ReadAsync(chunk, token);
            var hadToWait = !reading.IsCompleted;
            var got = await reading.ConfigureAwait(false);
            if (hadToWait)
            {
                run.Restart();
            }

            if (got == 0)
            {
                return;
            }

            for (var done = 0; done < got;)
            {
                var at = (int)((_written + done) & Capacity - 1);
                var count = Math.Min(got - done, Capacity - at);
                chunk.AsSpan(done * channels, count * channels).CopyTo(_samples.AsSpan(at * channels));
                done += count;
            }

            Volatile.Write(ref _written, _written + got);
            // Back once it played on as long as a play waits for: one that answers and closes again is still dropped.
            if (_cameThisConnection < _readyFrames && _cameThisConnection + got >= _readyFrames)
            {
                SetReconnecting(0);
            }

            _cameThisConnection += got;
        }
    }
}
