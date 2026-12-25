using System;
using System.Collections.Generic;
using System.Diagnostics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Effects;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalGraphicsDevice
{
    private const ulong NanosecondsInMillisecond = 1_000_000;

    private readonly List<(TimelineSemaphore Timeline, ulong Value)> _signals = [];
    private MetalFrame[] _frames = [];

    // Kept itself, not found by CurrentFrame: that moves on even while a frame broken off is still open.
    private MetalFrame _recorded;
    private bool _withheld;

    public string LastFrameError { get; private set; }

    public uint CurrentFrame { get; private set; }

    public uint MaxFramesInFlight => Math.Max(1u, MainDevice.Settings.FramesInFlight);

    /// <summary>False: the viewport of each draw turns the picture over.</summary>
    public bool IsClipSpaceYUp => false;

    public ulong FrameTicket { get; private set; }

    public bool HasNoFramesInFlight
    {
        get
        {
            if (_recorded != null || _aside != null || !IsAsideDone(_lastAside))
            {
                return false;
            }

            foreach (var frame in _frames)
            {
                if (!frame.Commands.IsDone && !MainDevice.IsLost)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public double LastGpuFrameMs { get; private set; }

    public ulong DeviceMemoryBytes => MainDevice.Device.CurrentAllocatedSize;

    public ulong DeviceMemoryBudgetBytes => MainDevice.Device.RecommendedMaxWorkingSetSize;

    public double LastFenceWaitMs { get; private set; }

    public bool CanPresent { get; private set; }

    public bool HasSwapchainImage { get; private set; }

    public bool FrameWithheld { get; private set; }

    public bool IsFrameIncomplete => false;

    /// <summary>What is uploaded from now: the pages of the frame, or of the work aside being recorded.</summary>
    public DynamicBufferPool Pages => _aside != null ? _asidePages : (_recorded ?? TakeFrames()[CurrentFrame]).Pages;

    private MetalCommands Commands => _aside ?? _recorded?.Commands ??
        throw new InvalidOperationException("Nothing is drawn or copied outside a frame.");

    public bool BeginDraw(float depth = 0f, uint stencil = 0, Action beforeRenderPass = null)
    {
        LeaveBrokenOffFrame();
        CanPresent = false;
        LastFrameError = null;
        _withheld = false;
        FrameWithheld = false;
        if (MainDevice.IsLost)
        {
            LastFrameError = "the device is lost";
            return false;
        }

        WaitForCurrentFrame();
        if (MainDevice.IsLost || !_frames[CurrentFrame].Commands.IsDone)
        {
            // Lost meanwhile: the wait is over, but not what the card did with the memory of that frame.
            LastFrameError = "the device was lost";
            return false;
        }

        FrameTicket++;
        MainDevice.ReleaseRetired();
        MainDevice.ShaderHotReload.ApplyTo(this);
        if (Presenter is { IsReady: false })
        {
            return false;
        }

        var frame = _frames[CurrentFrame];
        frame.Pages.Reset();
        frame.Commands.Begin();
        _recorded = frame;
        TargetOrigin = default;
        beforeRenderPass?.Invoke();
        BeginRendering(false, depth, stencil);
        return true;
    }

    public void EndDraw()
    {
        HasSwapchainImage = false;
        FrameWithheld = _withheld;
        _withheld = false;
        if (!FrameWithheld)
        {
            HasSwapchainImage = Presenter?.AcquireNextImage() ?? true;
        }

        EndPass();
        _resumePending = false;
    }

    public void Submit()
    {
        if (_recorded == null)
        {
            return;
        }

        EndPass();
        _recorded.Commands.Commit();
        foreach (var (timeline, value) in _signals)
        {
            // Gone already, if its frame was broken off and it was let go of since.
            if (!timeline.IsDisposed)
            {
                MainDevice.Queue.Signal(timeline.Metal.Event, value);
            }
        }

        _signals.Clear();
        // In flight until the signals are queued, or a timeline let go of meanwhile would be freed before its own.
        _recorded = null;
        CanPresent = !FrameWithheld && HasSwapchainImage;
    }

    /// <summary>Moves on to the next frame here, not in BeginDraw: what is taken by its number is taken before that.</summary>
    public void FrameEnded() => CurrentFrame = (CurrentFrame + 1) % MaxFramesInFlight;

    public void WithholdFrame() => _withheld = true;

    /// <summary>Nothing to do: every frame is on the one queue, after the frame that signals. A wait queued for a
    /// signal that never comes would stop the whole card.</summary>
    public void WaitForTimeline(TimelineSemaphore timeline, ulong value, PipelineStages stage)
    {
    }

    public void SignalTimeline(TimelineSemaphore timeline, ulong value) => _signals.Add((timeline, value));

    public ulong UploadFrameData<T>(ReadOnlySpan<T> data) where T : unmanaged => Pages.Upload(data);

    public GraphicsResult WaitForFramesInFlight(ulong timeout)
    {
        var started = Stopwatch.GetTimestamp();
        foreach (var frame in _frames)
        {
            var passed = (ulong)Stopwatch.GetElapsedTime(started).TotalNanoseconds;
            var left = timeout > passed ? (timeout - passed) / NanosecondsInMillisecond : 0;
            if (!MainDevice.Queue.Wait(frame.Commands.Number, left))
            {
                return MainDevice.IsLost ? GraphicsResult.DeviceLost : GraphicsResult.Timeout;
            }
        }

        return GraphicsResult.Success;
    }

    public GraphicsPresenter CreatePresenter(PresentationParameters parameters, string name = "") =>
        parameters.PresenterType switch
        {
            PresenterType.RenderTarget or PresenterType.Headless =>
                new RenderTargetGraphicsPresenter(this, parameters, name),

            // Goes with the device, as outputs count on: they drop it, and it holds the layer and its images.
            PresenterType.Swapchain => ToDispose(new MetalLayerPresenter(this, parameters, name)),
            _ => throw new NotSupportedException($"The Metal back end shows no {parameters.PresenterType} yet.")
        };

    public bool SurfaceComposesWithAlpha(PresentationParameters parameters) => true;

    /// <summary>The frames in flight, made as the first draws or uploads: many devices do neither.</summary>
    private MetalFrame[] TakeFrames()
    {
        if (_frames.Length == 0)
        {
            var frames = new MetalFrame[MaxFramesInFlight];
            for (var i = 0; i < frames.Length; i++)
            {
                frames[i] = new MetalFrame(new MetalCommands(MainDevice.Device, MainDevice.Queue),
                    new DynamicBufferPool(this));
            }

            // Whole at once: a device drawing on another thread asks this one about its frames.
            _frames = frames;
        }

        return _frames;
    }

    private void WaitForCurrentFrame()
    {
        var commands = TakeFrames()[CurrentFrame].Commands;
        var started = Stopwatch.GetTimestamp();
        MainDevice.Queue.Wait(commands.Number);
        LastFenceWaitMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        LastGpuFrameMs = commands.GpuMilliseconds;
    }

    private void LeaveBrokenOffFrame()
    {
        // A frame broken off before its Submit: what it recorded is thrown away.
        EndPass();
        if (_recorded != null)
        {
            _recorded.Commands.Abandon();
            _recorded = null;
        }

        // Its signals stay for the next Submit: whoever asks for their value would wait for good.
        _resumePending = false;
        LetGoOfSetAside();
    }

    private void DisposeFrames()
    {
        foreach (var frame in _frames)
        {
            MainDevice.Queue.Wait(frame.Commands.Number);
            frame.Dispose();
        }

        _frames = [];
        MainDevice.Queue.Wait(_lastAside);
        foreach (var (pages, _) in _spareAsidePages)
        {
            pages.Dispose();
        }

        _spareAsidePages.Clear();
    }
}
