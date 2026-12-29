using System.Diagnostics;

namespace Adamantium.Pulsar.Playback;

/// <summary>The output of a playback's own engine: when it runs. Until disposed, so that a play is heard at once and
/// without a click; or only while there is something to play, as on iOS, which takes an application whose device runs
/// for one that plays - on the lock screen and to other applications - though it plays silence.</summary>
internal sealed class PlaybackOutput : IDisposable
{
    // Between two tracks, or at a pause taken back at once, the device goes on.
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private readonly IAudioOutput _output;
    private readonly AudioEngine _engine;
    private readonly bool _runsOnDemand;
    private readonly Func<bool> _isNeeded;
    private readonly Action _settle;
    private readonly Timer _resting;
    private bool _isRunning;
    private bool _isDisposed;

    /// <summary>Of <paramref name="output"/>, disposed with it. Running on demand, it asks
    /// <paramref name="isNeeded"/>, on any thread, and calls <paramref name="settle"/> for what changed while the
    /// device rests; else it is started here.</summary>
    public PlaybackOutput(IAudioOutput output, AudioEngine engine, bool runsOnDemand, Func<bool> isNeeded,
        Action settle)
    {
        _settle = settle;
        _output = output;
        _engine = engine;
        _runsOnDemand = runsOnDemand;
        _isNeeded = isNeeded;
        if (!runsOnDemand)
        {
            output.Start(engine);
        }

        _resting = new Timer(_ => StopIfIdle(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>What is played changed: on demand, the output starts where it is needed now, and stops a little later
    /// where it is not. An iPad takes 0.2 s to open its device: the caller is not held up by it.</summary>
    public void Update()
    {
        if (!_runsOnDemand)
        {
            return;
        }

        if (_isNeeded())
        {
            Task.Run(StartIfNeeded);
        }
        else if (!TrySettle())
        {
            _resting.Change(Rest, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
        }

        _resting.Dispose();
        _output.Stop();
        _output.Dispose();
    }

    // Late, it may find nothing playing, as between two tracks: the device is left its rest.
    private void StartIfNeeded()
    {
        lock (_lock)
        {
            if (!_isDisposed && _isNeeded())
            {
                Start();
            }
        }
    }

    private void StopIfIdle()
    {
        lock (_lock)
        {
            if (!_isDisposed && !_isNeeded())
            {
                Stop();
                _settle();
            }
        }
    }

    // False while the device runs, opens or stops, without waiting for it.
    private bool TrySettle()
    {
        if (!_lock.TryEnter())
        {
            return false;
        }

        try
        {
            if (_isRunning)
            {
                return false;
            }

            if (!_isDisposed)
            {
                _settle();
            }

            return true;
        }
        finally
        {
            _lock.Exit();
        }
    }

    private void Start()
    {
        if (_isRunning)
        {
            return;
        }

        try
        {
            _output.Start(_engine);
            _isRunning = true;
        }
        catch (Exception e)
        {
            Trace.TraceWarning("The audio output did not start: {0}", e.Message);
        }
    }

    private void Stop()
    {
        if (!_isRunning)
        {
            return;
        }

        try
        {
            _output.Stop();
        }
        catch (Exception e)
        {
            Trace.TraceWarning("The audio output had failed: {0}", e.Message);
        }

        _isRunning = false;
    }
}
