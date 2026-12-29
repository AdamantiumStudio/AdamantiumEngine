using Adamantium.Pulsar.Mixing;

namespace Adamantium.Pulsar;

/// <summary>Sound written to a file as it plays, on a thread of its own, until <see cref="Stop"/>: what is heard of a bus,
/// made by <see cref="AudioEngine.Record"/>; or what <see cref="Write"/> is given - a node of a graph's sound -, made by
/// <see cref="AudioRecording(Stream, SoundEncoding)"/>. <see cref="RecordsBus"/> tells the first from the second.</summary>
public sealed class AudioRecording : IDisposable
{
    private const int ReadFrames = 4096;
    private const int Channels = 2;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);

    private readonly AudioEngine _engine;
    private readonly ISoundEncoder _encoder;
    private readonly Thread _thread;
    private long _end = long.MaxValue;
    private long _frames;
    private string _problem;
    private bool _stopping;
    private int _stopped;

    /// <summary>Records what <see cref="Write"/> is given to the stream as a file of the encoding, 48 kHz stereo. Refused
    /// for the stream or the encoding, the stream is disposed - <see cref="SoundFile.Create"/> owns it.</summary>
    /// <exception cref="ArgumentException">The stream can not be written; it is disposed.</exception>
    /// <exception cref="NotSupportedException">The encoding's codec is not one written; the stream is disposed.</exception>
    public AudioRecording(Stream stream, SoundEncoding encoding)
        : this(null, default, SoundFile.Create(stream, AudioFormat.Default, encoding))
    {
        Start();
    }

    internal AudioRecording(AudioEngine engine, BusId bus, ISoundEncoder encoder)
    {
        _engine = engine;
        _encoder = encoder;
        Bus = bus;
        _thread = new Thread(Run) { IsBackground = true, Name = "Pulsar recording" };
    }

    internal BusId Bus { get; }

    public bool RecordsBus => _engine != null;

    public long Frames => Volatile.Read(ref _frames);

    public string Problem => Volatile.Read(ref _problem);

    internal RecordedFrames Recorded { get; } = new();

    /// <summary>On the thread that plays the sound, from one place at a time: stereo frames, two samples each, at 48 kHz.
    /// What finds the file two seconds behind is left out, and told of by <see cref="Problem"/>; what comes once it is
    /// stopped, untold.</summary>
    /// <exception cref="InvalidOperationException">It records a bus: its engine writes it.</exception>
    public void Write(ReadOnlySpan<float> samples)
    {
        if (_engine != null)
        {
            throw new InvalidOperationException("A bus's recording is written by its engine.");
        }

        if (Volatile.Read(ref _stopped) == 0)
        {
            Recorded.Write(samples, samples.Length / Channels, 1, 1);
        }
    }

    /// <summary>Ends it: what was played until now is written and the file finished; then <see cref="Problem"/> says what went wrong, if anything.
    /// A call while another is ending it waits as well.</summary>
    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 0)
        {
            _engine?.EndRecording(this);
            Volatile.Write(ref _end, Recorded.Written);
            Volatile.Write(ref _stopping, true);
        }

        if (_thread.IsAlive)
        {
            _thread.Join();
        }
    }

    public void Dispose() => Stop();

    internal void Start() => _thread.Start();

    private void Run()
    {
        var samples = new float[ReadFrames * Channels];
        try
        {
            while (true)
            {
                var stopping = Volatile.Read(ref _stopping);
                var end = Volatile.Read(ref _end);
                int read;
                while ((read = Recorded.Read(samples, end)) > 0)
                {
                    _encoder.Write(samples.AsSpan(0, read * Channels));
                    Volatile.Write(ref _frames, _frames + read);
                }

                if (stopping)
                {
                    break;
                }

                TellOfDropped();
                Thread.Sleep(Pause);
            }

            _encoder.Finish();
            TellOfDropped();
        }
        catch (Exception exception)
        {
            Volatile.Write(ref _problem, exception.Message);
        }
        finally
        {
            _encoder.Dispose();
        }
    }

    private void TellOfDropped()
    {
        var dropped = Recorded.Dropped;
        if (dropped > 0 && Problem == null)
        {
            Volatile.Write(ref _problem, $"The recording fell behind the sound: {dropped} frames were left out.");
        }
    }
}
