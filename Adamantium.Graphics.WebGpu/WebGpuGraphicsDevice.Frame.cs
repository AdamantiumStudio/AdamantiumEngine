using System;
using System.Collections.Generic;
using System.Diagnostics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Effects;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    private const ulong ConstantPageSize = 512 * 1024;

    private static readonly TimeSpan LongestHold = TimeSpan.FromMilliseconds(100);

    private readonly List<(TimelineSemaphore Timeline, ulong Value)> _signals = [];
    private GpuCommandEncoder _encoder;
    private bool _writesMemory;
    private DynamicBufferPool _framePages;
    private DynamicBufferPool _constantPages;
    private bool _withheld;
    private bool _leftOut;
    private bool _hasDrawn;
    private long _incompleteSince;

    public string LastFrameError { get; private set; }

    public uint CurrentFrame => 0;

    public uint MaxFramesInFlight => 1;

    public ulong FrameTicket { get; private set; }

    public bool HasNoFramesInFlight => _encoder == null;

    public bool IsClipSpaceYUp => true;

    public double LastGpuFrameMs => 0;

    public ulong DeviceMemoryBytes => MainDevice.DeviceMemory.Size + (ulong)long.Max(0, MainDevice.ImageBytes);

    public ulong DeviceMemoryBudgetBytes => 0;

    public double LastFenceWaitMs => 0;

    public bool CanPresent { get; private set; }

    public bool HasSwapchainImage { get; private set; }

    public bool FrameWithheld { get; private set; }

    public bool IsFrameIncomplete { get; private set; }

    public DynamicBufferPool FramePages => _framePages ??= new DynamicBufferPool(this);

    public DynamicBufferPool ConstantPages =>
        _constantPages ??= new DynamicBufferPool(this, ConstantPageSize, hasAddresses: false);

    public bool BeginDraw(float depth = 0f, uint stencil = 0, Action beforeRenderPass = null)
    {
        LeaveBrokenOffFrame();
        CanPresent = false;
        LastFrameError = null;
        _withheld = false;
        _leftOut = false;
        _hasDrawn = false;
        FrameWithheld = false;
        IsFrameIncomplete = false;
        if (MainDevice.IsLost)
        {
            LastFrameError = "the device is lost";
            return false;
        }

        FrameTicket++;
        MainDevice.BeginFrame();
        MainDevice.ShaderHotReload.ApplyTo(this);
        if (Presenter is { IsReady: false })
        {
            return false;
        }

        FramePages.Reset();
        ConstantPages.Reset();
        _encoder = MainDevice.Device.CreateCommandEncoder();
        TargetOrigin = default;
        beforeRenderPass?.Invoke();
        BeginRendering(false, depth, stencil);
        return true;
    }

    public void EndDraw()
    {
        HasSwapchainImage = false;
        IsFrameIncomplete = _leftOut;
        FrameWithheld = HoldsIncomplete() || _withheld;
        _withheld = false;
        if (!FrameWithheld)
        {
            HasSwapchainImage = Presenter?.AcquireNextImage() ?? true;
            if (Presenter is WebGpuCanvasPresenter canvas)
            {
                canvas.HoldsDrawing = _hasDrawn && !_leftOut;
            }
        }

        EndPass();
        _resumePending = false;
    }

    public void Submit()
    {
        if (_encoder == null)
        {
            return;
        }

        EndPass();
        MainDevice.Device.Queue.Submit(_encoder.Finish());
        _encoder = null;
        _writesMemory = false;
        foreach (var (timeline, value) in _signals)
        {
            ((WebGpuTimelineImplementation)timeline.Implementation).Value = value;
        }

        _signals.Clear();
        CanPresent = !FrameWithheld && HasSwapchainImage;
    }

    /// <summary>Submits what the frame has recorded, if a compute shader writes the device memory in it: a copy of that
    /// memory made next has what it wrote. The frame goes on, its rendering opened again by the next draw.</summary>
    public void SubmitMemoryWrites()
    {
        if (!_writesMemory)
        {
            return;
        }

        LeaveRenderingForTransfers();
        MainDevice.Device.Queue.Submit(_encoder.Finish());
        _encoder = MainDevice.Device.CreateCommandEncoder();
        _writesMemory = false;
    }

    public void FrameEnded()
    {
    }

    public void WithholdFrame() => _withheld = true;

    /// <summary>Nothing to wait for: one queue does the work in the order it was submitted.</summary>
    public void WaitForTimeline(TimelineSemaphore timeline, ulong value, PipelineStages stage)
    {
    }

    public void SignalTimeline(TimelineSemaphore timeline, ulong value) => _signals.Add((timeline, value));

    public ulong UploadFrameData<T>(ReadOnlySpan<T> data) where T : unmanaged => FramePages.Upload(data);

    public GraphicsPresenter CreatePresenter(PresentationParameters parameters, string name = "") =>
        parameters.PresenterType switch
        {
            PresenterType.RenderTarget or PresenterType.Headless =>
                new RenderTargetGraphicsPresenter(this, parameters, name),
            PresenterType.Swapchain => new WebGpuCanvasPresenter(this, parameters, name),
            _ => throw new NotSupportedException($"The WebGPU back end shows no {parameters.PresenterType} yet.")
        };

    public bool SurfaceComposesWithAlpha(PresentationParameters parameters) => true;

    private bool HoldsIncomplete()
    {
        if (!IsFrameIncomplete)
        {
            _incompleteSince = 0;
            return false;
        }

        if (_incompleteSince == 0)
        {
            _incompleteSince = Stopwatch.GetTimestamp();
        }

        // Most pipelines are ready in a moment, a cached one at once: till then nothing on the screen goes and returns.
        return Stopwatch.GetElapsedTime(_incompleteSince) < LongestHold;
    }

    private void LeaveBrokenOffFrame()
    {
        // A frame broken off before its Submit: what it recorded is thrown away.
        EndPass();
        _encoder?.Dispose();
        _encoder = null;
        _writesMemory = false;
        _signals.Clear();
        _resumePending = false;
        LetGoOfSetAside();
    }

    private GpuCommandEncoder FrameEncoder() =>
        _encoder ?? throw new InvalidOperationException("Nothing is drawn or copied outside a frame.");
}
