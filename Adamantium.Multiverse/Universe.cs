using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.Core.DependencyInjection;
using Adamantium.DarkMatter;
using Adamantium.Engine.Compiler.Models;
using Adamantium.ECS;
using Adamantium.ECS.Audio;
using Adamantium.ECS.Components;
using Adamantium.ECS.Physics;
using Adamantium.Multiverse.Events;
using Adamantium.Multiverse.Input;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Pulsar;
using Adamantium.Win32;
using Serilog;

namespace Adamantium.Multiverse;

public class Universe : IUniverse
{
    private readonly Dictionary<UniverseOutput, EntityService> drawSystems = [];
    private static readonly ImmutableArray<MaterialTexture> TextureSlots = [.. Enum.GetValues<MaterialTexture>()];
    private readonly ConcurrentQueue<Entity> entitiesAdded = new();
    private volatile bool deviceResourcesLost;
    private bool isStopped;

    private readonly DisposeCollector unloadContentCollector;
        
    private readonly UniversePlatform platform;
    private CancellationTokenSource cancellationTokenSource;
    private readonly Thread loopThread;

    private double accumulatedFrameTime;
    private AppTime appTime;

    private double totalSeconds;
    private volatile bool simulationPauseRequested;
    private volatile bool isSimulationPaused;
    private bool isFramePaused;

    private readonly System.Diagnostics.Stopwatch renderTimer = new();
    private double renderSeconds, renderWindow, gpuMilliseconds;
    private int renderedFrames;

    private Double fpsTime;
    private Int32 fpsCounter;

    private readonly Dictionary<Object, OutputContext> contextsMapping;

    private static readonly TimeSpan LongestWaitForShown = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan PlayedGamepadPeriod = TimeSpan.FromMilliseconds(8);
    private static readonly TimeSpan IdleGamepadPeriod = TimeSpan.FromMilliseconds(250);
    private const int IdleHostedFrameMs = 16;
    private const int FailedFrameBackoffMs = 100;

    private Thread hostedLoop;
    private readonly object hostedFrameGate = new();
    // Held by the loop while it readies the outputs and while it draws: a drawing where it stands goes only while the
    // loop is held elsewhere - in the game's step - never beside the loop's own drawing, nor its GPU calls.
    private readonly Lock drawing = new();
    private int hostedLoopHolds;
    private volatile FrameMode frameMode;
    private volatile uint frameLimit;
    private long hostedFrameDueAt;
    private volatile bool isPaused;
    private readonly Channel<UniverseMessage> messages = Channel.CreateUnbounded<UniverseMessage>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = true });
    private Task<bool> messageAwaited;
    private readonly HashSet<UniverseOutput> outputsAsked = [];
    private bool everyOutputAsked = true;
    private readonly UniverseWatcher watcher;
    private readonly FrameTimeSmoother frameTimes = new();
    private string lastFailedFrame;
    private int hostedFramesDrawn;
    private long hostedFpsSince;
    private long hostedDrawnAt;
    private Single fps;
    private Single renderFps;
    private double drawTimeMs;
    private double gpuTimeMs;

    /// <summary>
    /// <paramref name="container"/> is the process's: the host has registered its surfaces and windows there.
    /// </summary>
    public Universe(
        UniverseMode mode,
        bool enableDebug,
        IDependencyContainer container,
        IGraphicsDeviceService graphicsDeviceService = null)
    {
        Mode = mode;

        Container = container ?? throw new ArgumentNullException(nameof(container));
        UniverseBuilder.Build(Container);
            
        appTime = new AppTime();
        contextsMapping = new Dictionary<Object, OutputContext>();
        IsFixedTimeStep = false;
        DesiredFPS = 60;
        Satellites = new Satellites();
        Assets = CreateAssetService();

        ModelConverter = new ModelConverter();
        unloadContentCollector = new DisposeCollector();
        ShutDownMode = ShutDownMode.OnMainWindowClosed;
            
        EventAggregator = new UniverseEventAggregator();
        Satellites.Add<IUniverseEventAggregator>(EventAggregator);
        EventAggregator.GetEvent<UniverseOutputRemovedEvent>().Subscribe(OnOutputRemoved);
        EventAggregator.GetEvent<UniverseOutputCreatedEvent>().Subscribe(OnOutputCreated);
        var factory = Container.Resolve<IGraphicsDeviceFactory>();

        if (mode == UniverseMode.Standalone)
        {
            var settings = Container.IsRegistered<GraphicsSettings>()
                ? Container.Resolve<GraphicsSettings>()
                : GraphicsSettings.CreateDefault();
            GraphicsDeviceService = new GraphicsDeviceService(factory, enableDebug, settings);
            //GraphicsDeviceService.CreateMainDevice("Universe", enableDynamicRendering);
        }
        else
        {
            //GraphicsDeviceService = Container.Resolve<IGraphicsDeviceService>();
            GraphicsDeviceService = graphicsDeviceService;
        }
            
        platform = new UniversePlatform(this);
        EntityWorld = new EntityWorld(Container, Satellites);
        EntityWorld.EntityManager.EntityAdded += OnEntityAdded;
        watcher = new UniverseWatcher(Invalidate, Invalidate);
        watcher.Watch(EntityWorld);

        Satellites.Add<IUniverseWatcher>(watcher);
        Satellites.Add<IUniverse>(this);
        Satellites.Add<IAdamantiumApplication>(this);
        Satellites.Add<IUniversePlatform>(platform);
        Satellites.Add<IAssetService>(Assets);
        Satellites.Add(ModelConverter);
        Satellites.Add<IGraphicsDeviceService>(GraphicsDeviceService);
        Satellites.Add(InputActions);

        Stopped += ResetWorld;
        loopThread = new Thread(RunLoop);
    }
        
    protected IUniverseEventAggregator EventAggregator { get; }
        
    public EntityWorld EntityWorld { get; }

    /// <summary>
    /// What this universe has its own of; its services reach them through <see cref="Adamantium.ECS.EntityWorld.Satellites"/>.
    /// </summary>
    public Satellites Satellites { get; }

    public IGraphicsDeviceService GraphicsDeviceService { get; set; }

    /// <summary>
    /// The actions of this universe, read each frame right after the input - and after what is shown over the scene
    /// (<see cref="IInputOverlay"/>) took the pointer it is over -, through the <see cref="IInputRouting"/> in
    /// <see cref="Satellites"/>; without one they stay idle.
    /// </summary>
    public InputActions InputActions { get; } = new();

    public bool IsInitialized { get; private set; }
    public bool IsPaused
    {
        get => isPaused;
        private set => isPaused = value;
    }
        
    /// <summary>
    /// Calling this method will pause running service
    /// </summary>
    public void Pause()
    {
        if (!IsPaused)
        {
            IsPaused = true;
            Paused?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Calling this method will resume running service
    /// </summary>
    public void Resume()
    {
        if (IsPaused)
        {
            IsPaused = false;
            Resumed?.Invoke(this, EventArgs.Empty);
            messages.Writer.TryWrite(new UniverseMessage(null, null));
        }
    }

    /// <summary>
    /// Stops the game while drawing goes on: no time passes for the services and no input reaches them. Set from any
    /// thread; the change takes effect with the next frame.
    /// </summary>
    public bool IsSimulationPaused
    {
        get => isSimulationPaused;
        set
        {
            simulationPauseRequested = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Read only collection of <see cref="UniverseOutput"/>s
    /// </summary>
    public IReadOnlyList<UniverseOutput> Outputs => platform.Outputs;


    /// <summary>
    /// Main <see cref="UniverseOutput"/>
    /// </summary>
    public UniverseOutput MainOutput => platform.MainWindow;

    public bool IsFixedTimeStep { get; set; }
    public double TimeStep => 1.0d / DesiredFPS;
        
    public UInt32 DesiredFPS { get; set; }

    /// <summary>CPU cost of one drawn frame (recording and submitting), averaged over the last second; 0 while the
    /// universe has drawn nothing for a second.</summary>
    public Double DrawTimeMs
    {
        get => DrawnLately ? drawTimeMs : 0;
        private set => drawTimeMs = value;
    }

    /// <summary>Frames per second the universe's rendering could sustain, from <see cref="DrawTimeMs"/> - not the rate its
    /// host ticks it at; 0 while it has drawn nothing for a second.</summary>
    public Single RenderFps
    {
        get => DrawnLately ? renderFps : 0;
        private set => renderFps = value;
    }

    /// <summary>GPU time of one drawn frame, averaged over the last second; other queues' work running meanwhile counts
    /// too. 0 while the universe has drawn nothing for a second.</summary>
    public Double GpuTimeMs
    {
        get => DrawnLately ? gpuTimeMs : 0;
        private set => gpuTimeMs = value;
    }

    /// <summary>Frames the universe has actually run a second, over the last second: what the eye sees.</summary>
    public Single Fps
    {
        get => DrawnLately ? fps : 0;
        private set => fps = value;
    }

    private bool DrawnLately =>
        hostedLoop == null || Stopwatch.GetElapsedTime(Volatile.Read(ref hostedDrawnAt)).TotalSeconds <= 1;

    /// <summary>
    /// Condition on which the loop will be exited
    /// </summary>
    public ShutDownMode ShutDownMode { get; set; }
        
    public UniverseMode Mode { get; }
        
    public string Title { get; set; }
        
    public bool IsRunning => cancellationTokenSource != null && cancellationTokenSource.IsCancellationRequested != true;

    public void InitializeUniverse()
    {
        InitializeBeforeRun();
    }

    /// <summary>
    /// Services which could be added to the universe
    /// </summary>
    public IDependencyContainer Container { get; }
        
    /// <summary>Loads this universe's assets.</summary>
    public AssetService Assets { get; set; }

    /// <summary>
    /// Built-in model converter to import model directly in engine
    /// </summary>
    public ModelConverter ModelConverter { get; set; }

    protected virtual void Initialize()
    {
    }
        
    private void ResetWorld(object sender, EventArgs e)
    {
        EntityWorld.Reset();
    }

    /// <summary>An asset service that loads as <see cref="Assets"/> does - cooked artifacts first, models and textures
    /// on this universe's devices - but keeps what it loads apart, so whoever made it unloads it alone.</summary>
    public AssetService CreateAssetService()
    {
        var assets = new AssetService(Container, Satellites);
        // Cooked artifacts win over raw source.
        assets.Resolvers.Add(new CookedAssetResolver());
        assets.Resolvers.Add(new FileSystemAssetResolver());
        // The texture reader takes its device from the Satellites at load time, when it exists.
        assets.Readers.Add(typeof(SceneData), new SceneDataAssetReader());
        assets.Readers.Add(typeof(Texture), new TextureAssetReader());
        assets.Readers.Add(typeof(PhysicsMaterial), new PhysicsMaterialAssetReader());
        assets.Readers.Add(typeof(InputScheme), new InputSchemeAssetReader());
        assets.Readers.Add(typeof(Sound), new SoundAssetReader());
        assets.Readers.Add(typeof(SoundData), new SoundDataAssetReader());
        return assets;
    }

    IAssetService IUniverse.CreateAssetService() => CreateAssetService();

    private void RemoveRenderProcessor(UniverseOutput window)
    {
        lock (drawSystems)
        {
            if (drawSystems.Remove(window, out var system))
            {
                system.IsActive = false;
                EntityWorld.RemoveService(system);
            }
        }
    }

    /// <summary>
    /// Creates the service that draws <paramref name="window"/>; it is removed together with the output.
    /// </summary>
    public T CreateRenderService<T>(UniverseOutput window) where T : EntityService
    {
        var system = EntityWorld.CreateService<T>(EntityWorld, window);
        lock (drawSystems)
        {
            drawSystems.Add(window, system);
        }

        return system;
    }

    /// <summary>
    /// Run the loop on default control
    /// </summary>
    public void Run()
    {
        if (IsRunning) return;

        RunInternal();
    }

    /// <summary>
    /// Run the loop on the selected control
    /// </summary>
    /// <param name="context">Control which will be used for creating corresponding <see cref="UniverseOutput"/> and
    /// further rendering, or an output made already</param>
    public void Run(object context)
    {
        if (IsRunning) return;

        Run(context as UniverseOutput ?? CreateOutputFromContext(context));
    }

    /// <summary>
    /// Runs one frame on the host's tick. While paused it only frees the outputs taken out meanwhile, and its own clock
    /// resumes where it stopped.
    /// </summary>
    public void RunOnce(AppTime time)
    {
        if (IsPaused)
        {
            platform.RemoveWindowsInternal();
            RestartFrameClock();
            Fps = 0;
            return;
        }

        StartFrame(true);
        UpdateAppTime(MeasureFrameTime());
        PrepareFrame();

        Update(SimulationTime());
        lock (drawing)
            ExecuteDrawSequence2(appTime);

        FrameFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Runs a universe hosted by another platform on a thread of its own, at its own pace: each frame waits until its
    /// outputs' previous frames were shown, so it draws no more often than it is seen, and its host no longer drives it
    /// with <see cref="RunOnce"/>. Stops with <see cref="ShutDown"/>.
    /// </summary>
    public void StartHostedLoop()
    {
        if (Mode == UniverseMode.Standalone || hostedLoop != null) return;

        InitializeBeforeRun();
        hostedLoop = new Thread(RunHostedLoop) { IsBackground = true, Name = $"Universe {Title}" };
        hostedLoop.Start();
    }

    /// <summary>Whether this universe runs its own loop (see <see cref="StartHostedLoop"/>).</summary>
    public bool RunsOwnLoop => hostedLoop != null;

    /// <summary>
    /// Holds the loop of <see cref="StartHostedLoop"/> between two frames until <see cref="ResumeHostedLoop"/>, waiting
    /// for the frame in progress to finish: for whoever remakes the devices it draws with.
    /// </summary>
    public void SuspendHostedLoop()
    {
        Interlocked.Increment(ref hostedLoopHolds);
        lock (hostedFrameGate)
        {
        }
    }

    /// <summary>Lets the loop held by <see cref="SuspendHostedLoop"/> go on.</summary>
    public void ResumeHostedLoop()
    {
        Interlocked.Decrement(ref hostedLoopHolds);
    }

    /// <summary>How the own loop paces its frames; set from any thread.</summary>
    public FrameMode FrameMode
    {
        get => frameMode;
        set
        {
            frameMode = value;
            watcher.IsWatching = value == FrameMode.OnDemand;
            messages.Writer.TryWrite(new UniverseMessage(null, null));
        }
    }

    /// <summary>The most frames the own loop runs a second; 0 for as many as its outputs show. Set from any thread.
    /// </summary>
    public UInt32 FrameLimit
    {
        get => frameLimit;
        set => frameLimit = value;
    }

    /// <summary>Asks for a frame of every output: what the world shows has changed. From any thread; under
    /// <see cref="Multiverse.FrameMode.OnDemand"/> the loop sleeps until something asks, under
    /// <see cref="Multiverse.FrameMode.Continuous"/> every frame draws every output and nothing is asked.</summary>
    public void Invalidate()
    {
        if (frameMode == FrameMode.OnDemand || IsPaused)
        {
            messages.Writer.TryWrite(new UniverseMessage(null, null));
        }
    }

    /// <summary>Asks for a frame of <paramref name="output"/> alone: what changed is its own - its input, its size, its
    /// camera. From any thread.</summary>
    public void Invalidate(UniverseOutput output)
    {
        if (frameMode == FrameMode.OnDemand || IsPaused)
        {
            messages.Writer.TryWrite(new UniverseMessage(output, null));
        }
    }

    /// <summary>Runs <paramref name="action"/> on the universe's thread before its next frame, then draws every output:
    /// how anything outside the loop changes the world, with no race against a frame. From any thread.</summary>
    public void Post(Action action)
    {
        messages.Writer.TryWrite(new UniverseMessage(null, action));
    }

    // Counted from when the frame before was due, not from when it ended, so the waits' errors do not add up; a frame
    // that took longer than its share starts the count anew.
    private void WaitForFrameDue()
    {
        var limit = frameLimit;
        if (limit == 0)
        {
            hostedFrameDueAt = 0;
            return;
        }

        var step = Stopwatch.Frequency / limit;
        var now = Stopwatch.GetTimestamp();
        hostedFrameDueAt = Math.Clamp(hostedFrameDueAt + step, now, now + step);
        var wait = Stopwatch.GetElapsedTime(now, hostedFrameDueAt);
        if (wait > TimeSpan.Zero)
        {
            cancellationTokenSource.Token.WaitHandle.WaitOne(wait);
        }
    }

    private void RunHostedLoop()
    {
        if (OperatingSystem.IsWindows())
        {
            Win32Interop.TimeBeginPeriod(1);
        }

        try
        {
            OnStarted();
            while (IsRunning)
            {
                if (Volatile.Read(ref hostedLoopHolds) > 0)
                {
                    RestartFrameClock();
                    Thread.Sleep(1);
                    continue;
                }

                if (frameMode == FrameMode.OnDemand && !FramesAsked())
                {
                    WaitForMessageOrGamepad();
                    continue;
                }

                bool drawn;
                bool paused;
                try
                {
                    lock (hostedFrameGate)
                    {
                        if (Volatile.Read(ref hostedLoopHolds) > 0 || !IsRunning) continue;

                        paused = IsPaused;
                        drawn = paused ? RunPausedFrame() : RunHostedFrame();
                    }
                }
                catch (Exception exception)
                {
                    ReportFailedFrame(exception);
                    FrameFailed?.Invoke(this, exception);
                    everyOutputAsked = true;
                    Thread.Sleep(FailedFrameBackoffMs);
                    continue;
                }

                if (paused)
                {
                    if (IsPaused)
                    {
                        WaitForMessage();
                    }

                    continue;
                }

                CountHostedFrame(drawn);
                if (!drawn)
                {
                    Thread.Sleep(IdleHostedFrameMs);
                }

                WaitForFrameDue();
            }
        }
        catch (Exception exception)
        {
            Log.Logger.Fatal(exception, "Universe loop stopped");
            cancellationTokenSource.Cancel();
        }
        finally
        {
            OnStopped();
            if (OperatingSystem.IsWindows())
            {
                Win32Interop.TimeEndPeriod(1);
            }
        }
    }

    private void ReportFailedFrame(Exception exception)
    {
        var what = exception.GetType().FullName + ": " + exception.Message;
        if (what == lastFailedFrame)
        {
            return;
        }

        lastFailedFrame = what;
        Log.Logger.Error(exception, "A frame of the universe failed; the loop goes on");
    }

    private bool RunPausedFrame()
    {
        platform.RemoveWindowsInternal();
        RestartFrameClock();
        Fps = 0;
        TakeMessages();
        return false;
    }

    private bool RunHostedFrame()
    {
        StartFrame(false);
        WaitUntilShown();
        UpdateAppTime(frameTimes.Next(MeasureFrameTime()));
        PrepareFrame();

        Update(SimulationTime());
        bool drawn;
        lock (drawing)
        {
            drawn = ExecuteDrawSequence2(appTime);
            EndScene();
        }

        FrameFinished?.Invoke(this, EventArgs.Empty);
        return drawn;
    }

    private bool FramesAsked() =>
        everyOutputAsked || outputsAsked.Count > 0 || messages.Reader.TryPeek(out _) || watcher.Owes;

    private void WaitForMessage() => WaitForMessage(Timeout.InfiniteTimeSpan);

    // Whether one came in that long. One wait on the channel serves every call until a message ends it.
    private bool WaitForMessage(TimeSpan longest)
    {
        messageAwaited ??= messages.Reader.WaitToReadAsync(cancellationTokenSource.Token).AsTask();
        try
        {
            if (!messageAwaited.Wait(longest))
            {
                return false;
            }
        }
        catch (AggregateException) when (cancellationTokenSource.IsCancellationRequested)
        {
        }

        messageAwaited = null;
        return true;
    }

    // Not every system tells of a gamepad's input - XInput is only ever asked -, so the sleeping loop looks for itself:
    // often while one is played with.
    private void WaitForMessageOrGamepad()
    {
        var areRead = platform.ReadsGamepads;
        if (!WaitForMessage(areRead ? PlayedGamepadPeriod : IdleGamepadPeriod) && platform.Gamepads.HasNews(areRead))
        {
            watcher.Watch();
        }
    }

    private void TakeMessages()
    {
        watcher.Woken();
        everyOutputAsked |= frameMode == FrameMode.Continuous;
        while (messages.Reader.TryRead(out var message))
        {
            if (message.Action != null)
            {
                RunPosted(message.Action);
                everyOutputAsked = true;
            }
            else if (message.Output == null)
            {
                everyOutputAsked = true;
            }
            else
            {
                outputsAsked.Add(message.Output);
            }
        }
    }

    private static void RunPosted(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "An action posted to the universe failed");
        }
    }

    private void StartFrame(bool everyOutput)
    {
        TakeMessages();
        everyOutputAsked |= everyOutput | watcher.TakeFrame();
        MarkOutputsDrawn();
    }

    private void MarkOutputsDrawn()
    {
        foreach (var output in platform.Outputs)
        {
            output.IsDrawnThisFrame = everyOutputAsked || outputsAsked.Contains(output);
        }

        everyOutputAsked = false;
        outputsAsked.Clear();
    }

    private void WaitUntilShown()
    {
        foreach (var output in platform.Outputs)
        {
            if (output.IsDrawnThisFrame && output.IsVisible)
            {
                output.WaitUntilShown(LongestWaitForShown);
            }
        }
    }

    // A universe's clock is its own frames, whoever drives them; a hosted one may run several frames to one of its
    // host's. A gap without frames - startup, a minimized window, a stalled thread - moves it by one long frame at most.
    private double MeasureFrameTime()
    {
        var now = Stopwatch.GetTimestamp();
        var elapsed = frameMeasuredAt == 0 ? 0 : Stopwatch.GetElapsedTime(frameMeasuredAt, now).TotalSeconds;
        frameMeasuredAt = now;
        return Math.Min(elapsed, LongestFrame);
    }

    // A gap the universe spent outside its frames - paused or held - counts no time.
    private void RestartFrameClock()
    {
        frameMeasuredAt = 0;
        frameTimes.Restart();
    }

    private const double LongestFrame = 0.25;

    private long frameMeasuredAt;

    /// <summary>
    /// Run the loop on the selected control
    /// </summary>
    /// <param name="window"><see cref="UniverseOutput"/> which will be used for rendering</param>
    public void Run(UniverseOutput window)
    {
        if (IsRunning) return;
            
        platform.AddOutput(window);
        RunInternal();
    }

    private void RunInternal()
    {
        InitializeBeforeRun();
            
        //RunLoop();
        loopThread.Start();

        if (Mode == UniverseMode.Standalone)
        {
            platform.Run(cancellationTokenSource.Token);
            loopThread.Join();
        }
    }

    public void Submit()
    {
        if (IsPaused)
        {
            return;
        }

        EndScene();
    }

    private void OnInitialized()
    {
        IsInitialized = true;
        Initialized?.Invoke(this, EventArgs.Empty);
    }

    private void OnStarted()
    {
        Started?.Invoke(this, EventArgs.Empty);
    }

    public void AddOutput(UniverseOutput output)
    {
        platform.AddOutput(output);
    }

    /// <summary>
    /// Create new output and add it to the list of outputs
    /// </summary>
    /// <param name="width">Initial window width</param>
    /// <param name="height">Initial window height</param>
    public UniverseOutput CreateOutput(uint width = 1280, uint height = 720)
    {
        return platform.CreateOutput(width, height);
    }

    /// <summary>
    /// Create new output from context and add it to the list of outputs
    /// </summary>
    /// <param name="context">Window, in which Vulkan content will be rendered</param>
    public UniverseOutput CreateOutputFromContext(object context)
    {
        if (!contextsMapping.ContainsKey(context))
        {
            var outputContext = new OutputContext(context);
            var output = platform.CreateOutput(outputContext);
            contextsMapping.Add(context, outputContext);
            return output;
        }
        throw new ArgumentException("There is already an output created on the current context");
    }

    /// <summary>
    /// Create new output from context and add it to the list of outputs
    /// </summary>
    /// <param name="context">Window, in which Vulkan content will be rendered</param>
    /// <param name="surfaceFormat">Surface format</param>
    /// <param name="depthFormat">Depth buffer format</param>
    /// <param name="msaaLevel">MSAA level</param>
    public UniverseOutput CreateOutputFromContext(
        object context, 
        SurfaceFormat surfaceFormat, 
        DepthFormat depthFormat = DepthFormat.Depth32Stencil8X24, 
        MSAALevel msaaLevel = MSAALevel.None)
    {
        if (!contextsMapping.ContainsKey(context))
        {
            var window = platform.CreateOutput(context, surfaceFormat, depthFormat, msaaLevel);
            contextsMapping.Add(context, window.OutputContext);
            return window;
        }
        throw new ArgumentException("There is already an output created on the current context");
    }

    /// <summary>
    /// Remove an output from the list by its context
    /// </summary>
    /// <param name="context">Context of the output to remove</param>
    public void RemoveWindowByContext(object context)
    {
        platform.RemoveOutput(context);
        contextsMapping.Remove(context);
    }

    /// <summary>
    /// Switching presentation from one control to another
    /// </summary>
    /// <param name="oldContext">previous output context</param>
    /// <param name="newContext">new output context</param>
    public void SwitchContext(object oldContext, object newContext)
    {
        if (oldContext == null)
        {
            throw new ArgumentNullException(nameof(oldContext));
        }

        if (newContext == null)
        {
            throw new ArgumentNullException(nameof(newContext));
        }

        if (!contextsMapping.Remove(oldContext, out var oldOutputContext))
        {
            if (!contextsMapping.ContainsKey(newContext))
            {
                CreateOutputFromContext(newContext);
            }
            return;
        }
        var context = new OutputContext(newContext);
        platform.SwitchContext(oldOutputContext, context);
        contextsMapping[newContext] = context;
    }
        
    /// <summary>
    /// Updates the time for each frame
    /// </summary>
    /// <param name="elapsed">elapsed time from the last frame</param>
    protected void UpdateAppTime(double elapsed)
    {
        // The pause is taken once here, before the total moves, so a frame paused adds nothing to it.
        isSimulationPaused = simulationPauseRequested;
        isFramePaused = IsPaused || isSimulationPaused;
        if (!isFramePaused)
        {
            totalSeconds += elapsed;
        }
        if (appTime.FramesCount > 0 && appTime.FramesCount - 1 < UInt64.MaxValue)
        {
            appTime.FramesCount++;
        }
        else
        {
            appTime.FramesCount = 1;
        }

        appTime.FrameTime = elapsed;
        appTime.TotalTime = TimeSpan.FromSeconds(totalSeconds);
        CalculateFps(ref appTime);

    }

    /// <summary>
    /// Calculates FPS count
    /// </summary>
    private void CalculateFps(ref AppTime appTime)
    {
        fpsCounter++;
        fpsTime += appTime.FrameTime;
        if (fpsTime >= 1.0d)
        {
            appTime.Fps = (fpsCounter) / (Single)fpsTime;
            if (hostedLoop == null) Fps = appTime.Fps;
            fpsCounter = 0;
            fpsTime = 0;
        }
    }

    private void CountHostedFrame(bool drawn)
    {
        var now = Stopwatch.GetTimestamp();
        if (drawn)
        {
            hostedFramesDrawn++;
            Volatile.Write(ref hostedDrawnAt, now);
        }

        if (hostedFpsSince == 0)
        {
            hostedFpsSince = now;
            return;
        }

        var seconds = Stopwatch.GetElapsedTime(hostedFpsSince, now).TotalSeconds;
        if (seconds < 1) return;

        Fps = (Single)(hostedFramesDrawn / seconds);
        hostedFramesDrawn = 0;
        hostedFpsSince = now;
    }

    private AppTime SimulationTime()
    {
        return isFramePaused ? appTime with { FrameTime = 0 } : appTime;
    }

    private void RunLoop()
    {
        var finerTimers = IsFixedTimeStep && OperatingSystem.IsWindows();
        if (finerTimers)
        {
            Win32Interop.TimeBeginPeriod(1);
        }

        try
        {
            PlayOwnLoop();
        }
        catch (Exception exception)
        {
            Log.Logger.Fatal(exception, "Universe failed to stop");
        }
        finally
        {
            if (finerTimers)
            {
                Win32Interop.TimeEndPeriod(1);
            }
        }
    }

    private void PlayOwnLoop()
    {
        try
        {
            OnStarted();
            while (IsRunning)
            {
                var desiredFps = DesiredFPS;
                if (IsFixedTimeStep && desiredFps > 0)
                {
                    var step = 1.0d / desiredFps;
                    accumulatedFrameTime += MeasureFrameTime();
                    if (accumulatedFrameTime < step)
                    {
                        cancellationTokenSource.Token.WaitHandle.WaitOne((int)((step - accumulatedFrameTime) * 1000));
                        continue;
                    }
                }

                RunOwnFrame();
            }
        }
        catch (Exception exception)
        {
            Log.Logger.Fatal(exception, "Universe loop stopped");
            cancellationTokenSource.Cancel();
        }
        finally
        {
            OnStopped();
        }
    }

    private void RunOwnFrame()
    {
        StartFrame(true);
        UpdateAppTime(TakeAccumulatedFrameTime());
        PrepareFrame();

        Update(SimulationTime());
        lock (drawing)
            ExecuteDrawSequence(appTime);

        FrameFinished?.Invoke(this, EventArgs.Empty);
    }

    private void PrepareFrame()
    {
        lock (drawing)
        {
            MakePreparations();
            EntityWorld.ServiceManager.SyncProcessors();
        }
    }

    // The time of the loop's frame: all gathered since the last fixed step, if any, and the frame's posted actions.
    private double TakeAccumulatedFrameTime()
    {
        var frameTime = accumulatedFrameTime + MeasureFrameTime();
        accumulatedFrameTime = 0;
        return frameTime;
    }

    private void ExecuteDrawSequence(AppTime time)
    {
        if (!platform.HasOutputs) return;
                
        if (BeginScene())
        {
            Draw(time);
            EndScene();
        }
    }

    private bool ExecuteDrawSequence2(AppTime time)
    {
        if (!platform.HasOutputs && !EntityWorld.ServiceManager.HasActiveRenderingService) return false;

        var drawn = false;
        if (BeginScene())
        {
            renderTimer.Restart();
            if (Draw(time))
            {
                drawn = true;
                renderSeconds += renderTimer.Elapsed.TotalSeconds;
                renderedFrames++;
                foreach (var output in platform.Outputs)
                {
                    if (output.IsDrawnThisFrame && output.IsVisible)
                    {
                        gpuMilliseconds += output.GraphicsDevice?.LastGpuFrameMs ?? 0;
                    }
                }
            }
        }

        // Averaged over a second: one frame is noise.
        renderWindow += time.FrameTime;
        if (renderWindow < 1.0) return drawn;

        DrawTimeMs = renderedFrames > 0 ? renderSeconds * 1000.0 / renderedFrames : 0;
        RenderFps = renderSeconds > 0 ? (Single)(renderedFrames / renderSeconds) : 0;
        GpuTimeMs = renderedFrames > 0 ? gpuMilliseconds / renderedFrames : 0;

        renderWindow = 0;
        renderSeconds = 0;
        renderedFrames = 0;
        gpuMilliseconds = 0;
        return drawn;
    }

    private void InitializeBeforeRun()
    {
        if (IsInitialized) return;
            
        if (Mode == UniverseMode.Standalone)
        {
            GraphicsDeviceService.CreateMainDevice(string.IsNullOrEmpty(Title) ? "Universe" : Title);
        }

        cancellationTokenSource = new CancellationTokenSource();
            
        EntityWorld.Initialize();

        InitializeCore();
        LoadContentCore();
        OnInitialized();
    }

    private void InitializeCore()
    {
        GraphicsDeviceService.DeviceCreated += GraphicsDeviceCreated;
        GraphicsDeviceService.DeviceDisposing += GraphicsDeviceDisposing;
        GraphicsDeviceService.DeviceChangeEnd += GraphicsDeviceChanged;
        Initialize();
    }

    private void GraphicsDeviceChanged(object sender, EventArgs e)
    {
        deviceResourcesLost = true;
    }

    // It may have been made on a device gone since. Raised under the world's lock: looked at as the next frame starts.
    private void OnEntityAdded(object sender, EntityEventArgs added) => entitiesAdded.Enqueue(added.Entity);

    // The materials' textures that died with the old device are loaded again in every scene, shown or not, and on what
    // joined the world since. A skybox's is loaded again by what draws it.
    private void ReloadLostTextures()
    {
        if (deviceResourcesLost)
        {
            deviceResourcesLost = false;
            foreach (var scene in EntityWorld.Scenes)
            {
                var roots = scene.RootEntities;
                for (int i = 0; i < roots.Count; i++)
                {
                    roots[i].TraverseByLayer(ReloadLostTextures);
                }
            }
        }

        while (entitiesAdded.TryDequeue(out var added))
        {
            added.TraverseByLayer(ReloadLostTextures);
        }
    }

    // A texture the old device took with it is loaded again from where it came from, as it was.
    private void ReloadLostTextures(Entity entity)
    {
        if (entity.GetComponent<Material>() is not { } material)
        {
            return;
        }

        foreach (var slot in TextureSlots)
        {
            if (material.GetTexture(slot) is { IsDisposed: true }
                && material.GetTexturePath(slot) is { Length: > 0 } path)
            {
                material.SetTexture(slot, ReloadTexture(path, slot.LoadOptions()));
            }
        }
    }

    // A texture loaded again for the new device; none when it no longer loads, told in the log, so the rest still are.
    private ITexture ReloadTexture(string path, TextureLoadOptions options)
    {
        try
        {
            return Assets.Load<Texture>(path, options);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "The texture {Path} did not load again after the device changed", path);
            return null;
        }
    }

    private void LoadContentCore()
    {
        ContentLoading?.Invoke(this, EventArgs.Empty);
        LoadContent();
    }

    private void GraphicsDeviceCreated(object sender, EventArgs e)
    {
        LoadContentCore();
    }

    private void GraphicsDeviceDisposing(object sender, EventArgs e)
    {
        // Unsubscribed meanwhile, so the unload cannot recurse into it.
        GraphicsDeviceService.DeviceDisposing -= GraphicsDeviceDisposing;
        unloadContentCollector.DisposeAndClear();
        ContentUnloading?.Invoke(this, e);
        UnloadContent();
        GraphicsDeviceService.DeviceDisposing += GraphicsDeviceDisposing;
    }

    /// <summary>
    /// Method for updating the universe's logic
    /// </summary>
    /// <param name="time">AppTime contains elapsed time, total time and FPS</param>
    protected virtual void Update(AppTime time)
    {
        platform.UpdateInput(time);
        if (Satellites.TryGet<IInputOverlay>(out var overlay))
        {
            overlay.ReadInput();
        }

        if (Satellites.TryGet<IInputRouting>(out var routing))
        {
            InputActions.Update(routing.KeyboardInput, routing.PointerInput);
        }

        EntityWorld.ServiceManager.Update(time);
        EntityWorld.ServiceManager.Compute(time);
    }

    /// <summary>Whether this thread is inside a drawing now: held there by a debugger, what it evaluates is too.</summary>
    protected bool IsDrawingOnThisThread => drawing.IsHeldByCurrentThread;

    /// <summary>Draws every output once, the world as it stands - no step of the game, no action posted, no end of a
    /// frame: for a universe whose own thread is held where it stands, by a debugger, called on another thread that is
    /// let run meanwhile, or on the held one by what the debugger evaluates there - nothing while it is held inside a
    /// drawing. A size asked for since is taken first, as a frame's start takes it; a surface asked for, as the
    /// drawing does. Nothing - the outputs keep their last frame - while the loop readies the outputs or draws, held
    /// there or in a GPU call: whether anything was drawn. <paramref name="atBreakpointOrStep"/>: held at a statement of
    /// the game's code - what it moved since the last frame is drawn where it is
    /// (<see cref="EntityServiceManager.UpdateAtBreakpoint"/>); paused anywhere, it is drawn as the last frame placed it.
    /// </summary>
    public bool DrawAtBreakpoint(bool atBreakpointOrStep)
    {
        // Asked on the held thread - by a debugger's evaluation - inside a drawing it was held in: none runs inside it.
        if (IsDrawingOnThisThread || !drawing.TryEnter())
        {
            return false;
        }

        try
        {
            MakePreparations();
            // Held in its first frame, no service draws yet: the one the output that came in it brought is put in now.
            if (!EntityWorld.ServiceManager.HasActiveRenderingService)
                EntityWorld.ServiceManager.TakeInRenderingServices();
            EntityWorld.ServiceManager.SyncRenderingProcessors();
            // What the game moved since the last frame - a breakpoint in the loop that moves it - is drawn where it is.
            if (atBreakpointOrStep)
                EntityWorld.ServiceManager.UpdateAtBreakpoint();
            foreach (var output in platform.Outputs)
            {
                output.IsDrawnThisFrame = true;
            }

            if (!platform.HasOutputs || !BeginScene())
            {
                return false;
            }

            EntityWorld.ServiceManager.DrawsAtBreakpoint = true;
            var drawn = Draw(appTime);
            foreach (var output in platform.Outputs)
            {
                output.DisplayContent();
            }

            return drawn;
        }
        finally
        {
            EntityWorld.ServiceManager.DrawsAtBreakpoint = false;
            drawing.Exit();
        }
    }

    /// <summary>
    /// Method for preparation before drawing
    /// </summary>
    protected virtual bool BeginScene()
    {
        return GraphicsDeviceService.IsReady;
    }

    /// <summary>
    /// Method for drawing operation
    /// </summary>
    /// <param name="time">AppTime contains elapsed time from the last frame, total time and current FPS</param>
    /// <returns>True when anything was drawn: an output that is hidden or has no area yet draws nothing.</returns>
    protected virtual bool Draw(AppTime time)
    {
        return EntityWorld.ServiceManager.Draw(time);
    }

    /// <summary>
    /// Method for after drawing measures
    /// </summary>
    protected virtual void EndScene()
    {
        //Parallel.ForEach(platform.Windows, window => window.DisplayContent());
        foreach (var output in platform.Outputs)
        {
            if (output.IsDrawnThisFrame)
            {
                output.DisplayContent();
            }
        }

        //EntityWorld.ServiceManager.Submit();
        //EntityWorld.ServiceManager.Present();
        EntityWorld.ServiceManager.OnFrameEnded();
    }

    /// <summary>
    /// Called at the end of the universe to free all its resources
    /// </summary>
    protected virtual void UnloadContent()
    {

    }

    /// <summary>
    /// Applies the output and device changes at the start of the frame.
    /// </summary>
    protected virtual void MakePreparations()
    {
        platform.MakePreparationsForNextFrame();
        ReloadLostTextures();
        OutputsSettled?.Invoke(this, EventArgs.Empty);
    }

    private void DisposeGraphicsDeviceEvents()
    {
        if (GraphicsDeviceService != null)
        {
            GraphicsDeviceService.DeviceCreated -= GraphicsDeviceCreated;
            GraphicsDeviceService.DeviceDisposing -= GraphicsDeviceDisposing;
            GraphicsDeviceService.DeviceChangeEnd -= GraphicsDeviceChanged;
        }
    }

    private void FreeResources()
    {
        lock (this)
        {
            // Nothing of this universe may still be in flight on the GPU when its resources go.
            GraphicsDeviceService?.MainGraphicsDevice?.WaitIdle();
            contextsMapping.Clear();
            platform?.Dispose();
            Assets.Unload();
            DisposeGraphicsDeviceEvents();

            // Only a service this universe made is its to dispose; a hosted universe shares its host's.
            if (Mode == UniverseMode.Standalone)
            {
                (GraphicsDeviceService as IDisposable)?.Dispose();
            }
        }
    }
        
    /// <summary>
    /// Add <see cref="IDisposable"/> instance to dispose list, which will be disposed and cleared when UnloadContent will be called
    /// </summary>
    /// <param name="disposeArg">Instance which implements <see cref="IDisposable"/></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    protected T ToDisposeContent<T>(T disposeArg) where T : IDisposable
    {
        return unloadContentCollector.Collect(disposeArg);
    }

    private void OnOutputCreated(UniverseOutput output)
    {
        var entity = new CameraTemplate().BuildEntity(
            null, $"Main camera for {output.Name}", WorldPosition.Zero, Vector3<double>.ForwardLH, -Vector3<double>.Up,
            output.Width, output.Height, 0.1f, float.PositiveInfinity);
        entity.Transform.Position = new WorldPosition(0, -3, -20);
        var camera = entity.GetComponent<Camera>();
        camera.SetFreeLookAt(WorldPosition.Zero);
        output.Scene ??= EntityWorld.MainScene;
        EntityWorld.EntityManager.AddEntity(entity, output.Scene);
        output.OwnCamera = camera;
        output.Camera = camera;
    }

    private void OnOutputRemoved(UniverseOutput output)
    {
        RemoveRenderProcessor(output);
        if (output.OwnCamera?.Owner is { } ownCamera)
        {
            EntityWorld.EntityManager.RemoveEntity(ownCamera);
        }

        if (platform.Outputs.Count == 0 && ShutDownMode == ShutDownMode.OnLastWindowClosed)
        {
            ShutDown();
        }
    }
        
    /// <summary>
    /// Finish the loop and shut the universe down
    /// </summary>
    public virtual void ShutDown()
    {
        cancellationTokenSource?.Cancel();

        if (hostedLoop != null)
        {
            if (Thread.CurrentThread != hostedLoop)
            {
                hostedLoop.Join();
            }

            return;
        }

        // A universe driven by its host has no loop of its own to finish in: it stops here.
        if (Mode != UniverseMode.Standalone)
        {
            OnStopped();
        }
    }

    private void OnStopped()
    {
        if (isStopped)
        {
            return;
        }

        isStopped = true;
        messages.Writer.TryComplete();
        // The services let their resources go as they hear of it: the last frame, still on the card, must not read them.
        GraphicsDeviceService?.MainGraphicsDevice?.WaitIdle();
        ShuttingDown?.Invoke(this, EventArgs.Empty);
        FreeResources();
        Stopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Load content at startup after resources initialization
    /// </summary>
    protected virtual void LoadContent() { }

    public event EventHandler Initialized;
    public event EventHandler FrameFinished;

    /// <summary>Raised on the own loop's thread for each frame that threw: the loop tries the next one.</summary>
    public event EventHandler<Exception> FrameFailed;
    public event EventHandler OutputsSettled;
    public event EventHandler<EventArgs> Started;
    public event EventHandler<EventArgs> ShuttingDown;
    public event EventHandler<EventArgs> Stopped;
    public event EventHandler Paused;
    public event EventHandler Resumed;
    public event EventHandler<EventArgs> ContentLoading;
    public event EventHandler<EventArgs> ContentUnloading;
        
}