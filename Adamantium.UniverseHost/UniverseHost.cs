using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Imaging;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Multiverse.Remote;

namespace Adamantium.UniverseHost;

/// <summary>Plays a game with no window, for a viewer in another process: serves it <see cref="IUniverseHostService"/>,
/// and on its launch loads the game's code by path - the PDB beside it, for a debugger to see - builds its scene from its
/// content, starts its services and draws it by the scene's camera into surfaces the viewer shows.</summary>
public sealed class UniverseHost : IUniverseHostService, IDisposable
{
    private static readonly TimeSpan ViewerConnectionTimeout = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource<UniverseLaunch> _launchAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _stopping = new();
    private readonly Func<IDependencyContainer, IGameUniverse> _makeUniverse;
    private UniverseViewerConnection _connection;
    private IGameUniverse _universe;
    private RemoteUniverseOutput _output;
    private UniverseLaunch _launch;
    private GamePlayer _player;
    private BreakpointDrawing _drawing;
    // Whether the game stands where a debugger holds it: told by its viewer at a stop, forgotten as its loop ends a frame.
    private volatile bool _standing;
    private volatile bool _stopAsked;

    /// <summary>A host whose game plays in what <paramref name="makeUniverse"/> makes of the container - its own
    /// registrations added there first - or, with none, in a plain <see cref="GameUniverse"/>.</summary>
    public UniverseHost(Func<IDependencyContainer, IGameUniverse> makeUniverse = null)
    {
        _makeUniverse = makeUniverse ?? (container => new GameUniverse(container));
    }

    /// <summary>The exit code: 0 once the game played until stopped, else 1 - the reason written to the error output.
    /// </summary>
    public int ExitCode { get; private set; }

    /// <summary>Serves on <paramref name="pipeName"/>, waits for the viewer to launch the game and plays it until it is
    /// stopped or the viewer goes; returns once the universe stopped and the viewer let go.</summary>
    public void Serve(string pipeName)
    {
        using var connecting = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        connecting.CancelAfter(ViewerConnectionTimeout);
        try
        {
            _connection = UniverseViewerConnection.AcceptAsync(pipeName, this, connecting.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (_stopAsked)
        {
            return;
        }

        _ = _connection.Completion.ContinueWith(_ => Stop(), TaskScheduler.Default);
        Task.WhenAny(_launchAsked.Task, _connection.Completion).GetAwaiter().GetResult();
        if (!_launchAsked.Task.IsCompletedSuccessfully)
        {
            _stopped.TrySetResult();
            WaitForViewerToLetGo();
            return;
        }

        _launch = _launchAsked.Task.Result;
        try
        {
            Play();
        }
        catch (Exception exception)
        {
            Fail("the universe could not start: " + exception);
        }
        finally
        {
            _player?.Dispose();
            _stopped.TrySetResult();
        }

        WaitForViewerToLetGo();
    }

    /// <summary>Stops the game from any thread; <see cref="Serve"/> returns once it stopped.</summary>
    public void Stop()
    {
        _stopAsked = true;
        _stopping.Cancel();
        _launchAsked.TrySetCanceled();
        _launched.TrySetCanceled();
        _universe?.ShutDown();
    }

    public void Dispose()
    {
        if (_universe != null)
        {
            _universe.Started -= OnStarted;
            _universe.ShuttingDown -= OnShuttingDown;
            _universe.Stopped -= OnStopped;
            _universe.FrameFinished -= OnFrameFinished;
        }

        _output?.Dispose();
        _connection?.Dispose();
        _stopping.Dispose();
    }

    public Task LaunchAsync(UniverseLaunch launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launch);
        if (!_launchAsked.TrySetResult(launch))
        {
            throw new InvalidOperationException("The game is launched once.");
        }

        return _launched.Task.WaitAsync(cancellationToken);
    }

    // A size given or a surface asked for while the game stands is drawn where it stands; while it runs, its next frame
    // takes them.
    public void Resize(OutputSize drawn, OutputSize shown)
    {
        _output?.ResizeTo(drawn, shown);
        DrawIfStanding();
    }

    public void AskFrame(ulong frame) => _output?.TakeFrameRequest();

    public void AskNewSurface()
    {
        _output?.AskNewSurface();
        DrawIfStanding();
    }

    // Asked at a stop: the game stands from now until it is let go on (GoOnAsync).
    public void DrawAtBreakpoint(bool atBreakpointOrStep)
    {
        _standing = true;
        if (_drawing != null)
        {
            _drawing.AtBreakpointOrStep = atBreakpointOrStep;
            _drawing.Ask();
        }
    }

    // Answered at once, not when the drawing is done: a drawing that allocates may wait for a collection the threads the
    // debugger holds keep from running - it would wait for ever. It ends as soon as it can, beside the game let go on.
    public Task GoOnAsync(CancellationToken cancellationToken)
    {
        _standing = false;
        return Task.CompletedTask;
    }

    private void DrawIfStanding()
    {
        if (_standing)
            _drawing?.Ask();
    }

    // The game ran a frame: it does not stand, whatever was told last.
    private void OnFrameFinished(object sender, EventArgs e) => _standing = false;

    public void MovePointer(float x, float y, bool isOver) => _output?.MovePointer(new Vector2F(x, y), isOver);

    public void Focus(bool hasKeyboard) => _output?.Focus(hasKeyboard);

    public void TakeKeyboardInput(KeyboardInput input) => _output?.TakeKeyboardInput(input);

    public void TakeMouseInput(MouseInput input) => _output?.TakeMouseInput(input);

    public void TakeGestureInput(GestureInput input) => _output?.TakeGestureInput(input);

    public void TakeText(string text) => _output?.TakeText(text);

    public Task<string> CaptureSceneAsync(CancellationToken cancellationToken) => OnUniverseThread(() =>
    {
        using var stream = new MemoryStream();
        SceneCapture.Capture(_universe.EntityWorld.MainScene).Write(stream);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }, cancellationToken);

    public Task<byte[]> CaptureFrameAsync(CancellationToken cancellationToken) => OnUniverseThread(() =>
    {
        using var frame = _output.ReadFrame() ?? throw new InvalidOperationException("No frame was drawn.");
        using var stream = new MemoryStream();
        frame.Save(stream, ImageFileType.Png);
        return stream.ToArray();
    }, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Stop();
        return _stopped.Task.WaitAsync(cancellationToken);
    }

    private void Play()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var platform = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(platform);
        registry.RegisterInstance<IWindowingPlatform>(platform);
        _universe = _makeUniverse(container);
        _output = new RemoteUniverseOutput(_universe.Satellites.Get<IUniverseEventAggregator>(), _connection.Viewer,
            _connection.ViewerProcessId, _launch);
        // Before any of the game's code runs: a stop in its start is drawn too.
        if (_launch.IsDebugged)
            _drawing = new BreakpointDrawing(_universe, _output, () => _standing);
        _player = new GamePlayer(_universe, new GameLaunch
        {
            ScenePath = _launch.ScenePath,
            ContentFolders = _launch.ContentFolders ?? [],
            CodeAssemblies = _launch.CodeAssemblies ?? [],
            Sections = _launch.Sections ?? [],
            View = _launch.View
        });
        _player.ProblemFound += OnProblemFound;
        _universe.Started += OnStarted;
        _universe.ShuttingDown += OnShuttingDown;
        _universe.Stopped += OnStopped;
        _universe.FrameFinished += OnFrameFinished;
        _universe.Run(_output);
        if (!_stopAsked)
            Fail("the universe stopped by itself; the reason is above");
    }

    private async Task<T> OnUniverseThread<T>(Func<T> read, CancellationToken cancellationToken)
    {
        if (_universe == null || !_launched.Task.IsCompletedSuccessfully || _stopped.Task.IsCompleted)
        {
            throw new InvalidOperationException("The game is not playing.");
        }

        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _universe.Post(() =>
        {
            try
            {
                result.TrySetResult(read());
            }
            catch (Exception exception)
            {
                result.TrySetException(exception);
            }
        });
        if (await Task.WhenAny(result.Task, _stopped.Task).WaitAsync(cancellationToken) != result.Task)
        {
            throw new InvalidOperationException("The game stopped before it was read.");
        }

        return await result.Task;
    }

    private void WaitForViewerToLetGo() =>
        _connection.Completion.ContinueWith(_ => { }, TaskScheduler.Default).Wait();

    private void OnStarted(object sender, EventArgs e)
    {
        if (_stopAsked)
        {
            _universe.ShutDown();
            return;
        }

        var adapter = _universe.GraphicsDeviceService.MainGraphicsDevice.GraphicsAdapter;
        _connection.Viewer.Greet(new RemoteHello(Environment.ProcessId, adapter.DeviceUuid));
        _ = PrepareAsync();
    }

    private async Task PrepareAsync()
    {
        try
        {
            await _player.PrepareAsync();
            _universe.Post(StartPrepared);
        }
        catch (Exception exception)
        {
            Fail(exception.ToString());
        }
    }

    private void StartPrepared()
    {
        try
        {
            if (_output.SharingFailure is { } failure)
                throw new NotSupportedException(failure);

            _player.Start();
            _launched.TrySetResult();
        }
        catch (Exception exception)
        {
            Fail(exception.ToString());
        }
    }

    private void OnProblemFound(object sender, string problem) => Console.Error.WriteLine(problem);

    private void OnShuttingDown(object sender, EventArgs e)
    {
        _drawing?.Dispose();
        _drawing = null;
        _player.Stop();
        _connection.Viewer.EndUniverse();
    }

    private void OnStopped(object sender, EventArgs e) => _stopped.TrySetResult();

    private void Fail(string reason)
    {
        Console.Error.WriteLine("The game could not play: " + reason);
        ExitCode = 1;
        _launched.TrySetException(new InvalidOperationException(reason));
        Stop();
    }
}
