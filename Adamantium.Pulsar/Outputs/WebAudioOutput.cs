using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Adamantium.Pulsar.Outputs;

/// <summary>The sound of a page in a browser, by the Web Audio API. All of it is on the page's one thread, which the page's
/// frames hold too: more is buffered ahead than a device needs.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebAudioOutput(AudioFormat format, TimeSpan buffer) : IAudioOutput
{
    private const string Waits = "The browser lets the page sound once the user has pressed something on it.";
    private const int PeriodFrames = 1024;
    private static readonly TimeSpan LeastBuffer = TimeSpan.FromMilliseconds(200);

    private readonly int _bufferFrames = (int)format.FramesIn(buffer > LeastBuffer ? buffer : LeastBuffer);
    private readonly float[] _samples = new float[PeriodFrames * format.Channels];
    private OutputMeter _meter = new(format);
    private IAudioRenderer _renderer;
    private JSObject _player;
    private ExceptionDispatchInfo _failure;
    // What opens is of the start it was opened for: another start or a stop meanwhile leaves it behind.
    private int _start;
    private double _given;
    private bool _disposed;

    public AudioFormat Format => format;

    public AudioOutputState State { get; private set; }

    public string DeviceProblem { get; private set; }

    public TimeSpan Buffer => _renderer == null ? TimeSpan.Zero : format.DurationOf(_bufferFrames);

    public AudioOutputStatistics Statistics => _meter.Statistics;

    public void Start(IAudioRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_renderer != null)
        {
            throw new InvalidOperationException("The output is started already.");
        }

        _renderer = renderer;
        _failure = null;
        _meter = new OutputMeter(format);
        _given = 0;
        _start++;
        BeSilent(Waits);
        _ = OpenAsync(_start);
    }

    public void Stop()
    {
        End();
        var failure = _failure;
        _failure = null;
        failure?.Throw();
    }

    public void Dispose()
    {
        _disposed = true;
        End();
    }

    private async Task OpenAsync(int start)
    {
        try
        {
            await WebAudio.LoadAsync();
            var player = await WebAudio.OpenAsync(format.SampleRate, format.Channels,
                isRunning => OnStateChanged(start, isRunning), (played, ranDry) => OnPlayed(start, played, ranDry));
            if (start != _start)
            {
                Close(player);
                return;
            }

            _player = player;
            OnPlayed(start, 0, ranDry: false);
        }
        catch (JSException e)
        {
            if (start == _start)
            {
                Trace.TraceWarning("The page has no sound: {0}", e.Message);
                BeSilent(e.Message);
            }
        }
    }

    private void OnStateChanged(int start, bool isRunning)
    {
        if (start != _start)
        {
            return;
        }

        if (!isRunning)
        {
            BeSilent(Waits);
            return;
        }

        State = AudioOutputState.Running;
        DeviceProblem = null;
        _meter.ForgetLastFill();
    }

    // Keeps the buffer full ahead of what was played.
    private void OnPlayed(int start, double played, bool ranDry)
    {
        if (start != _start || _player == null)
        {
            return;
        }

        try
        {
            while (_given - played < _bufferFrames)
            {
                _meter.Render(_renderer, _samples);
                WebAudio.Give(_player, MemoryMarshal.AsBytes(_samples.AsSpan()));
                _given += PeriodFrames;
            }

            _meter.Filled(ranDry);
        }
        catch (Exception e)
        {
            End();
            _failure = ExceptionDispatchInfo.Capture(e);
            State = AudioOutputState.Failed;
        }
    }

    private void BeSilent(string problem)
    {
        State = AudioOutputState.Silent;
        DeviceProblem = problem;
    }

    private void End()
    {
        _start++;
        _renderer = null;
        State = AudioOutputState.Stopped;
        DeviceProblem = null;
        if (_player is { } player)
        {
            _player = null;
            Close(player);
        }
    }

    private static void Close(JSObject player)
    {
        WebAudio.Close(player);
        player.Dispose();
    }
}
