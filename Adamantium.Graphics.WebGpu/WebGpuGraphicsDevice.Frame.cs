using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Effects;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    private const ulong ConstantPageSize = 512 * 1024;

    private readonly List<(TimelineSemaphore Timeline, ulong Value)> _signals = [];
    private GpuCommandEncoder _encoder;
    private DynamicBufferPool _framePages;
    private DynamicBufferPool _constantPages;
    private bool _withheld;

    public string LastFrameError { get; private set; }

    public uint CurrentFrame => 0;

    public uint MaxFramesInFlight => 1;

    public ulong FrameTicket { get; private set; }

    public bool HasNoFramesInFlight => _encoder == null;

    public bool IsClipSpaceYUp => true;

    public double LastGpuFrameMs => 0;

    public double LastFenceWaitMs => 0;

    public bool CanPresent { get; private set; }

    public bool HasSwapchainImage { get; private set; }

    public bool FrameWithheld { get; private set; }

    public DynamicBufferPool FramePages => _framePages ??= new DynamicBufferPool(this);

    public DynamicBufferPool ConstantPages =>
        _constantPages ??= new DynamicBufferPool(this, ConstantPageSize, hasAddresses: false);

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
        if (_encoder == null)
        {
            return;
        }

        EndPass();
        MainDevice.Device.Queue.Submit(_encoder.Finish());
        _encoder = null;
        foreach (var (timeline, value) in _signals)
        {
            ((WebGpuTimelineImplementation)timeline.Implementation).Value = value;
        }

        _signals.Clear();
        CanPresent = !FrameWithheld && HasSwapchainImage;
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

    private void LeaveBrokenOffFrame()
    {
        // A frame broken off before its Submit: what it recorded is thrown away.
        EndPass();
        _encoder?.Dispose();
        _encoder = null;
        _signals.Clear();
        _resumePending = false;
        LetGoOfSetAside();
    }

    private GpuCommandEncoder FrameEncoder() =>
        _encoder ?? throw new InvalidOperationException("Nothing is drawn or copied outside a frame.");
}
