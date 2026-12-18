using Adamantium.Pulsar.Mixing;

namespace Adamantium.Pulsar;

/// <summary>What is heard of a bus, written to a file as it plays: made by <see cref="AudioEngine.Record"/>, ended by <see cref="Stop"/>.</summary>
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

    internal AudioRecording(AudioEngine engine, BusId bus, ISoundEncoder encoder)
    {
        _engine = engine;
        _encoder = encoder;
        Bus = bus;
        _thread = new Thread(Run) { IsBackground = true, Name = "Pulsar recording" };
    }

    public BusId Bus { get; }

    public long Frames => Volatile.Read(ref _frames);

    public string Problem => Volatile.Read(ref _problem);

    internal RecordedFrames Recorded { get; } = new();

    /// <summary>Ends it: what the bus has played until now is written and the file finished; then <see cref="Problem"/> says what went wrong, if anything.
    /// A call while another is ending it waits as well.</summary>
    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 0)
        {
            _engine.EndRecording(this);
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
