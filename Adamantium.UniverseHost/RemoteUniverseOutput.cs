using Adamantium.Core.Events;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Multiverse.Remote;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.UniverseHost;

/// <summary>An output shown in another process: its frames go to the viewer through shared GPU memory, its handles given
/// to the viewer's process, or through memory shared through a file - as the launch asks and the device allows - and
/// each new frame is told it; its size, pointer, keyboard and input come from the viewer.</summary>
internal sealed class RemoteUniverseOutput : UniverseOutput, ISharedSurfaceConsumer
{
    private readonly IUniverseViewer _viewer;
    private readonly int _viewerProcessId;
    private readonly FrameSharing _sharing;
    private readonly Guid _viewerDeviceUuid;
    private readonly uint _largestScreenWidth;
    private readonly uint _largestScreenHeight;
    private HandleTransfer _handles;
    private ISharedSurfaceProducer _producer;
    private SharedSurfaceDescriptor _descriptor;
    private ulong _announced;
    private OutputCursor _cursor;
    private Rectangle<float> _inputMethodCaret;
    private bool _inputMethodEnabled = true;
    private Vector2F _pointer;
    private OutputSize _displaySize;
    private volatile bool _pointerOver;
    private volatile bool _keyboardFocused;
    private volatile bool _newSurfaceAsked;

    public RemoteUniverseOutput(IEventAggregator universeEvents, IUniverseViewer viewer, int viewerProcessId,
        UniverseLaunch launch) : base(universeEvents)
    {
        _viewer = viewer;
        _viewerProcessId = viewerProcessId;
        _sharing = launch.FrameSharing;
        _viewerDeviceUuid = launch.ViewerDeviceUuid;
        _largestScreenWidth = launch.LargestScreenWidth;
        _largestScreenHeight = launch.LargestScreenHeight;
        var width = launch.Width;
        var height = launch.Height;
        Description = new UniverseOutputDescription(PresenterType.RenderTarget)
        {
            Width = width,
            Height = height,
            Format = PixelFormat.B8G8R8A8_UNORM,
            MsaaLevel = MSAALevel.X4
        };
        OutputContext = new OutputContext(this);
        ClientBounds = new Rectangle<int>(0, 0, (int)width, (int)height);
        UpdateViewportAndScissor(width, height);
    }

    public override UniverseOutputDescription Description { get; protected set; }

    public override OutputCursor Cursor
    {
        get => _cursor;
        set
        {
            if (value == _cursor)
            {
                return;
            }

            _cursor = value;
            _viewer.ShowCursor(value);
        }
    }

    public override Rectangle<float> InputMethodCaret
    {
        get => _inputMethodCaret;
        set
        {
            if (value == _inputMethodCaret)
            {
                return;
            }

            _inputMethodCaret = value;
            _viewer.ShowInputMethodCaret(value);
        }
    }

    public override bool IsInputMethodEnabled
    {
        get => _inputMethodEnabled;
        set
        {
            if (value == _inputMethodEnabled)
            {
                return;
            }

            _inputMethodEnabled = value;
            _viewer.EnableInputMethod(value);
        }
    }

    public override object NativeWindow => null;

    public override OutputState State => OutputState.Shown;

    public override bool IsKeyboardFocused => _keyboardFocused;

    public override bool IsPointerOver => _pointerOver;

    public override Vector2F PointerScreenPosition => _pointer;

    public override OutputSize DisplaySize =>
        _displaySize.PixelsPerPoint > PixelsPerPoint ? _displaySize : base.DisplaySize;

    /// <summary>Draws at the size <paramref name="drawn"/>, for a viewer that shows the frames at
    /// <paramref name="shown"/>.</summary>
    public void ResizeTo(OutputSize drawn, OutputSize shown)
    {
        PixelsPerPoint = drawn.PixelsPerPoint;
        _displaySize = shown;
        RequestResize(drawn.Width, drawn.Height);
    }

    /// <summary>The viewer asks for another frame: it has shown the ones before.</summary>
    public void TakeFrameRequest()
    {
        _descriptor?.Demand.Raise();
        Invalidate();
    }

    /// <summary>The viewer asks for surfaces it has not imported: the ones it has were imported by a view it left, and a
    /// second import would read frames the first gave back. Made on the next frame, at the same size.</summary>
    public void AskNewSurface()
    {
        _newSurfaceAsked = true;
        Invalidate();
    }

    public void MovePointer(Vector2F position, bool isOver)
    {
        _pointer = position;
        _pointerOver = isOver;
        Invalidate();
    }

    public void Focus(bool hasKeyboard)
    {
        _keyboardFocused = hasKeyboard;
        Invalidate();
    }

    public void TakeKeyboardInput(KeyboardInput input) => OnKeyInput(input);

    public void TakeMouseInput(MouseInput input) => OnMouseInput(input);

    public void TakeGestureInput(GestureInput input) => OnGestureInput(input);

    public void TakeText(string text) => OnTextInput(text);

    /// <summary>The last frame drawn; null before the output has a device. On the thread that draws it, after the frame
    /// was submitted.</summary>
    public Image ReadFrame()
    {
        if (Presenter?.GetCurrentImage() is not { } frame)
        {
            return null;
        }

        GraphicsDevice.WaitForFramesInFlight(ulong.MaxValue);
        return frame.ToImage();
    }

    public override void CopyOutput(IGraphicsDevice graphicsDevice)
    {
        if (SharingFailure != null || Presenter is not RenderTargetGraphicsPresenter { ResolveTexture: { } frame })
        {
            return;
        }

        ISharedSurfaceProducer producer;
        try
        {
            producer = _producer ??= CreateProducer(graphicsDevice);
        }
        catch (Exception exception) when (exception is NotSupportedException or PlatformNotSupportedException)
        {
            SharingFailure = exception.Message;
            return;
        }

        // Let go of here, on the thread that draws: the next frame starts a ring the viewer has not seen.
        if (_newSurfaceAsked)
        {
            _newSurfaceAsked = false;
            producer.Release(retire: true);
        }

        var shown = TakeDisplayedFrame(frame);
        producer.Produce(graphicsDevice, shown, shown.Width, shown.Height, inDevice: false);
    }

    /// <summary>Why the frames cannot be shared with the viewer; null while they can, or before the first frame.</summary>
    public string SharingFailure { get; private set; }

    public override void DisplayContent()
    {
        base.DisplayContent();
        _producer?.NoteSubmitted();
    }

    public override bool WaitUntilShown(TimeSpan timeout) => _producer?.WaitUntilShown(timeout) ?? true;

    public override Vector2F PointToSurface(Vector2F absolute) => absolute;

    public override void HoldPointer(bool hold, Vector2F origin) => _viewer.HoldPointer(hold, origin);

    void ISharedSurfaceConsumer.Bind(SharedSurfaceDescriptor descriptor)
    {
        _descriptor = descriptor;
        _announced = descriptor.Submitted;
        var buffers = new RemoteSurfaceBuffer[descriptor.BufferCount];
        buffers[0] = Describe(descriptor);
        for (var i = 1; i < buffers.Length; i++)
        {
            buffers[i] = Describe(descriptor.Others[i - 1]);
        }

        _viewer.ShowSurface(new RemoteSurface
        {
            Width = descriptor.Width,
            Height = descriptor.Height,
            Format = descriptor.Format,
            HandleType = descriptor.HandleType,
            Buffers = buffers,
            MemoryPath = descriptor.MemoryPath
        });
    }

    void ISharedSurfaceConsumer.Unbind(SharedSurfaceDescriptor descriptor)
    {
        if (ReferenceEquals(_descriptor, descriptor))
        {
            _descriptor = null;
        }
    }

    void ISharedSurfaceConsumer.NoteFrameSubmitted()
    {
        if (_descriptor is { } descriptor && descriptor.Submitted > _announced)
        {
            _announced = descriptor.Submitted;
            _viewer.ShowFrame(_announced);
        }
    }

    void ISharedSurfaceConsumer.AskFrame() => Invalidate();

    /// <summary>Whether the frames of a new size or a new ring reach the viewer only with the next frame: a game held
    /// where it stands draws that one too, on its drawing's thread, as no frame of its own comes.</summary>
    public bool HandsOverWithNextFrame => _producer?.HandsOverWithNextFrame == true;

    protected override void Dispose(bool disposeManagedResources)
    {
        _producer?.Release(retire: false);
        _handles?.Dispose();
        base.Dispose(disposeManagedResources);
    }

    // The producer is the device's, as the presenter is: the next frame makes one on the device that comes, which may
    // share where this one could not.
    protected override void ReleaseDeviceResources()
    {
        _producer?.Release(retire: false);
        _producer = null;
        SharingFailure = null;
        base.ReleaseDeviceResources();
    }

    protected override bool CanHandle(OutputContext context) => false;

    protected override void SwitchContext(OutputContext context)
    {
    }

    protected override void Initialize(OutputContext context)
    {
    }

    protected override void Initialize(
        OutputContext context,
        SurfaceFormat pixelFormat,
        DepthFormat depthFormat = DepthFormat.Depth32Stencil8X24,
        MSAALevel msaaLevel = MSAALevel.X4)
    {
    }

    private ISharedSurfaceProducer CreateProducer(IGraphicsDevice device)
    {
        var sameGpu = _viewerDeviceUuid != Guid.Empty && _viewerDeviceUuid == device.Adapter.DeviceUuid;
        var gpuHandles = _sharing == FrameSharing.GpuHandles
                         || _sharing == FrameSharing.Auto && OperatingSystem.IsWindows() && sameGpu
                         && SharedSurface.CanExport(device);
        if (gpuHandles)
        {
            _handles ??= new HandleTransfer(_viewerProcessId);
            return new SharedSurfaceProducer(this, SurfaceFormat.B8G8R8A8.UNorm);
        }

        return new HostMemorySurfaceProducer(this, SurfaceFormat.B8G8R8A8.UNorm, _largestScreenWidth,
            _largestScreenHeight);
    }

    private RemoteSurfaceBuffer Describe(SharedSurfaceDescriptor surface) =>
        surface.HandleType == SharedHandleType.HostMemory
            ? new RemoteSurfaceBuffer(0, surface.AllocationSize, 0, 0, surface.MemoryOffset, surface.CounterOffset)
            : new RemoteSurfaceBuffer(
                _handles.Give(surface.MemoryHandle),
                surface.AllocationSize,
                _handles.Give(surface.ProduceSemaphoreHandle),
                _handles.Give(surface.ConsumeSemaphoreHandle));
}
