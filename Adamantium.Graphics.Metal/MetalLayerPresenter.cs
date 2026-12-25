using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.QuartzCore;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Metal;
using QuantumBinding.Utils;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Graphics.Metal;

/// <summary>Shows frames in a window through its CAMetalLayer, which whoever made the window sizes.</summary>
internal sealed class MetalLayerPresenter : SwapChainGraphicsPresenter
{
    private const uint FewestImages = 2;
    private const uint MostImages = 3;
    private const ulong FramesTimeout = 1_000_000_000;

    private readonly MetalGraphicsDevice _device;
    private readonly MetalLayer _layer;
    private readonly ResidencySet _images;
    private ITexture _shown;
    private MetalDrawable _drawable;
    private PresentationParameters _built;

    public MetalLayerPresenter(MetalGraphicsDevice device, PresentationParameters description, string name = "")
        : base(description, name)
    {
        if (description.OutputHandle == IntPtr.Zero)
        {
            throw new ArgumentException("A window is drawn into through its CAMetalLayer; none is given.",
                nameof(description));
        }

        _device = device;
        _layer = new MetalLayer((nuint)description.OutputHandle, false);
        _layer.Retain();
        _layer.Device = device.MainDevice.Device;
        _images = _layer.ResidencySet;
        _images.Retain();
        device.MainDevice.Queue.AddMemory(_images);
        try
        {
            CreateSurfaces();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public override MetalGraphicsDevice GraphicsDevice => _device;

    public override Size<uint> SurfaceSize
    {
        get
        {
            var size = _layer.DrawableSize;
            return new Size<uint>((uint)size.Width, (uint)size.Height);
        }
    }

    public override ITexture GetImageByIndex(uint index) => _shown;

    public override ITexture GetCurrentImage() => _shown;

    public override bool AcquireNextImage()
    {
        // One given back to the layer first: it has few, and waits for one when all are out.
        LetGoOfDrawable();
        CanPresent = false;
        if (NeedsRebuild)
        {
            LastPresenterState = PresenterState.OutOfDate;
            return false;
        }

        using var pool = AutoreleasePool.Create();
        _drawable = _layer.NextDrawable();
        if (_drawable == null)
        {
            return false;
        }

        _drawable.Retain();
        var image = _drawable.Texture;
        if (image.Width != Width || image.Height != Height)
        {
            // The window was sized since it was asked above, from a thread of its own.
            LetGoOfDrawable();
            LastPresenterState = PresenterState.OutOfDate;
            return false;
        }

        image.Retain();
        _shown.Metal.ReplaceImage(image);
        _device.MainDevice.Queue.WaitFor(_drawable);
        return base.AcquireNextImage();
    }

    public override PresenterState Present()
    {
        // One present for each image taken: a frame skipped has none of its own.
        if (CanPresent)
        {
            CanPresent = false;
            _device.MainDevice.Queue.Show(_drawable);
            LastPresenterState = PresenterState.Success;
        }

        return LastPresenterState;
    }

    protected override bool TryUpdateWithoutRebuild()
    {
        if (LastPresenterState == PresenterState.OutOfDate || Width != _built.Width || Height != _built.Height ||
            MSAALevel != _built.MSAALevel || SurfaceFormat != _built.ImageFormat ||
            DepthFormat != _built.DepthFormat || Description.ImageColorSpace != _built.ImageColorSpace ||
            Description.TransparentComposition != _built.TransparentComposition)
        {
            return false;
        }

        SetPolicy();
        return true;
    }

    protected override void Rebuild()
    {
        IsReady = false;
        LetGoOfImages();
        CreateSurfaces();
        LastPresenterState = PresenterState.Success;
        IsReady = true;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        LetGoOfImages();
        base.Dispose(disposeManagedResources);
        _device.MainDevice.Queue.RemoveMemory(_images);
        _images.Dispose();
        _layer.Dispose();
    }

    private void CreateSurfaces()
    {
        // Metal ends the process over a format its layers do not show.
        if (SurfaceFormat.Value is not (PixelFormat.B8G8R8A8_UNORM or PixelFormat.B8G8R8A8_SRGB or
            PixelFormat.A2B10G10R10_UNORM_PACK32 or PixelFormat.R16G16B16A16_SFLOAT))
        {
            throw new NotSupportedException($"A Metal layer shows no {SurfaceFormat}.");
        }

        TakeSurfaceSize();
        ComposesWithAlpha = Description.TransparentComposition;
        // Never opaque to Core Animation: the images of an opaque layer come back late from the display to a queue of
        // Metal 4, some 40 a second. A window that hides what is below it has its frames drawn with an alpha of 1.
        CAMetalLayer.SetOpaque((IntPtr)_layer.NativePointer, false);
        _layer.PixelFormat = SurfaceFormat.MetalFormat();
        _layer.MaximumDrawableCount = Math.Clamp(BuffersCount, FewestImages, MostImages);
        SetColorSpace();
        SetPolicy();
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
        }, texture => MetalTextureImplementation.OfLayer(_device.MainDevice, texture, !ComposesWithAlpha),
            TextureUsage.ColorTarget, $"{Name}+Layer");
        CreateRenderTarget();
        CreateDepthBuffer();
        _built = Description.Clone();
    }

    /// <summary>Takes the size the layer has now: the window may be sized again before its loop hears of the last.</summary>
    private void TakeSurfaceSize()
    {
        var size = SurfaceSize;
        if (size.Width > 0 && size.Height > 0)
        {
            Description.Width = size.Width;
            Description.Height = size.Height;
            Viewport = new Viewport<float>(0, 0, size.Width, size.Height, 0, 1);
        }
    }

    private void SetColorSpace()
    {
        var isExtended = Description.ImageColorSpace == ColorSpace.ExtendedSRGBLinearExt;
        if (!isExtended && Description.ImageColorSpace != ColorSpace.SRGBNonlinear)
        {
            throw new NotSupportedException($"The Metal back end shows no {Description.ImageColorSpace} yet.");
        }

        var space = isExtended ? CGColorSpace.CreateExtendedLinearRgb() : CGColorSpace.CreateStandardRgb();
        _layer.Colorspace = space;
        _layer.WantsExtendedDynamicRangeContent = isExtended;
        CoreGraphicsInterop.Release(space);
    }

    /// <summary>Waits for the display unless told not to: Metal has nothing between, as Vulkan's mailbox is. Only a Mac
    /// may be told: an iPad always waits.</summary>
    private void SetPolicy()
    {
        if (OperatingSystem.IsMacOS())
        {
            _layer.DisplaySyncEnabled = Description.PresentPolicy != PresentPolicy.Immediate;
        }
    }

    private void LetGoOfImages()
    {
        if (_device.WaitForFramesInFlight(FramesTimeout) != GraphicsResult.Success)
        {
            _device.DeviceWaitIdle();
        }

        LetGoOfDrawable();
        CanPresent = false;
        _shown?.Dispose();
        _shown = null;
        DisposeFrameSurfaces();
    }

    private void LetGoOfDrawable()
    {
        _drawable?.Dispose();
        _drawable = null;
    }
}
