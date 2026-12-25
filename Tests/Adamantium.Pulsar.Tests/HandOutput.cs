namespace Adamantium.Pulsar.Tests;

/// <summary>An output that says how it was started and stopped, and asks for sound only when a test has it.</summary>
internal sealed class HandOutput : IAudioOutput
{
    private readonly float[] _block = new float[2 * 480];
    private IAudioRenderer _renderer;
    private int _starts;

    public AudioFormat Format => AudioFormat.Default;

    public AudioOutputState State => IsRunning ? AudioOutputState.Running : AudioOutputState.Stopped;

    public string DeviceProblem => null;

    public TimeSpan Buffer => TimeSpan.Zero;

    public AudioOutputStatistics Statistics => default;

    public bool IsRunning => Volatile.Read(ref _renderer) != null;

    public int Starts => Volatile.Read(ref _starts);

    public bool IsDisposed { get; private set; }

    /// <summary>The device is open once this is set.</summary>
    public ManualResetEventSlim Opening { get; set; } = new(true);

    public void Start(IAudioRenderer renderer)
    {
        Interlocked.Increment(ref _starts);
        Opening.Wait();
        Volatile.Write(ref _renderer, renderer);
    }

    public void Stop() => Volatile.Write(ref _renderer, null);

    public void Dispose() => IsDisposed = true;

    /// <summary>Plays 10 ms, where it runs.</summary>
    public void Play() => Volatile.Read(ref _renderer)?.Render(_block, Format);
}
