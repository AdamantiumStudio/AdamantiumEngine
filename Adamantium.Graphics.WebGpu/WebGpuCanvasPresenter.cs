using System;
using System.Globalization;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>Shows frames on a canvas of the page, which has the size of the presenter: whoever sizes the one sizes the
/// other.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuCanvasPresenter : SwapChainGraphicsPresenter
{
    private readonly WebGpuGraphicsDevice _device;
    private readonly GpuCanvasContext _context;
    private ITexture _shown;
    private GpuTexture _image;

    public WebGpuCanvasPresenter(WebGpuGraphicsDevice device, PresentationParameters description, string name = "")
        : base(description, name)
    {
        _device = device;
        _context = GetContext(device.MainDevice.Gpu, description.OutputHandle);
        CreateSurfaces();
    }

    public override WebGpuGraphicsDevice GraphicsDevice => _device;

    /// <summary>Whether the canvas has lost what was drawn on it, as one does that is sized or set up anew.</summary>
    public bool IsEmptied { get; private set; }

    /// <summary>Whether something is drawn on the canvas over its background, nothing left out.</summary>
    public bool HoldsDrawing { get; set; }

    public override ITexture GetImageByIndex(uint index) => _shown;

    public override ITexture GetCurrentImage() => _shown;

    public override bool AcquireNextImage()
    {
        // The canvas gives another image each frame and takes the last one back by itself.
        var image = _context.GetCurrentTexture();
        _shown.WebGpu.ReplaceImage(image);
        _image?.Dispose();
        _image = image;
        IsEmptied = false;
        return base.AcquireNextImage();
    }

    /// <summary>Nothing to do: the browser shows what was drawn once the page's turn ends.</summary>
    public override PresenterState Present()
    {
        LastPresenterState = PresenterState.Success;
        return LastPresenterState;
    }

    protected override void Rebuild()
    {
        IsReady = false;
        DisposeFrameSurfaces();
        CreateSurfaces();
        IsReady = true;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        base.Dispose(disposeManagedResources);
        LetGoOfImage();
        _context.Unconfigure();
        _context.Dispose();
    }

    private static GpuCanvasContext GetContext(Gpu gpu, IntPtr handle)
    {
        var number = handle.ToString(CultureInfo.InvariantCulture);
        var mark = $"data-adamantium-canvas=\"{number}\"";
        using var canvas = gpu.FindElement($"canvas[{mark}]") ??
                           throw new ArgumentException($"The page has no canvas with {mark}.");
        return gpu.GetCanvasContext(canvas);
    }

    private void CreateSurfaces()
    {
        // Told here: the page would throw from the middle of a frame.
        if (SurfaceFormat.Value is not (PixelFormat.B8G8R8A8_UNORM or PixelFormat.R8G8B8A8_UNORM or
            PixelFormat.R16G16B16A16_SFLOAT))
        {
            throw new NotSupportedException($"A canvas shows no {SurfaceFormat}.");
        }

        IsEmptied |= HoldsDrawing;
        HoldsDrawing = false;
        LetGoOfImage();
        ComposesWithAlpha = Description.TransparentComposition;
        _context.Configure(new GpuCanvasConfiguration
        {
            Device = _device.MainDevice.Device,
            Format = SurfaceFormat.WebGpuFormat(_device.MainDevice.GraphicsAdapter),
            AlphaMode = ComposesWithAlpha ? GpuCanvasAlphaMode.Premultiplied : GpuCanvasAlphaMode.Opaque
        });
        _shown = Texture.CreateFrom(_device, new TextureDescription
        {
            Width = Width,
            Height = Height,
            Depth = 1,
            Dimension = TextureDimension.Texture2D,
            ArrayLayers = 1,
            MipLevels = 1,
            Usage = TextureUsage.ColorTarget,
            Format = SurfaceFormat,
            ImageAspect = TextureAspects.Color,
            Samples = MSAALevel.None
        }, texture => WebGpuTextureImplementation.OfCanvas(_device.MainDevice, texture), TextureUsage.ColorTarget,
            $"{Name}+Canvas");
        CreateRenderTarget();
        CreateDepthBuffer();
    }

    private void LetGoOfImage()
    {
        _shown?.Dispose();
        _shown = null;
        _image?.Dispose();
        _image = null;
    }
}
