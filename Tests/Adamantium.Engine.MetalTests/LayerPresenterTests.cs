using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Metal;
using NUnit.Framework;
using PixelFormat = Adamantium.Imaging.PixelFormat;
using Texture = Adamantium.Graphics.Texture;
using TextureUsage = Adamantium.Graphics.Core.TextureUsage;

namespace Adamantium.Engine.MetalTests;

/// <summary>Frames shown through a CAMetalLayer that is in no window: the images it gives hold what was drawn.</summary>
[TestFixture]
public class LayerPresenterTests
{
    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;
    private MetalLayer _layer;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();

        // Read back below, which an image only drawn into is not for.
        _layer = new MetalLayer { FramebufferOnly = false, DrawableSize = new CGSize { Width = 64, Height = 64 } };
    }

    [TearDown]
    public void CloseCard()
    {
        _metal?.Dispose();
        _layer?.Dispose();
    }

    [Test]
    public void ALayer_ShowsEachFrame_AlsoOnceItHasAnotherSize()
    {
        using var presenter = _device.CreatePresenter(Describe(64, 64, MSAALevel.X4), "layer");

        // More frames than the layer has images: each is given back.
        for (var frame = 0; frame < 8; frame++)
        {
            var color = new Color((byte)(frame * 30), (byte)255, (byte)0, (byte)255);
            Assert.That(ShowFrame(presenter, color), Is.EqualTo(color), $"frame {frame}");
        }

        _layer.DrawableSize = new CGSize { Width = 96, Height = 32 };
        Assert.That(presenter.NeedsRebuild, Is.True);
        Assert.That(presenter.Resize(96, 32), Is.True);

        Assert.That(ShowFrame(presenter, Colors.Blue), Is.EqualTo(Colors.Blue));
        Assert.That(presenter.NeedsRebuild, Is.False);
    }

    [Test]
    public void AFrameOfASizeTheLayerHasNoMore_IsNotShown()
    {
        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
        _layer.DrawableSize = new CGSize { Width = 32, Height = 32 };

        Assert.That(Draw(presenter, Colors.Red), Is.False);
        Assert.That(presenter.Present(), Is.EqualTo(PresenterState.OutOfDate));

        presenter.Resize(32, 32);
        Assert.That(ShowFrame(presenter, Colors.Red), Is.EqualTo(Colors.Red));
    }

    [Test]
    public void AWithheldFrame_LeavesTheNextOneToBeShown()
    {
        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
        for (var frame = 0; frame < 4; frame++)
        {
            Prepare(presenter, Colors.Red);
            Assert.That(_device.BeginDraw(), Is.True);
            _device.WithholdFrame();
            _device.EndDraw();
            Assert.That(_device.HasSwapchainImage, Is.False);
            _device.Submit();
            _device.FrameEnded();
        }

        Assert.That(ShowFrame(presenter, Colors.Green), Is.EqualTo(Colors.Green));
    }

    [Test]
    public void ThePolicy_ChangesWithoutNewImages()
    {
        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
        var shown = presenter.GetCurrentImage();
        var parameters = presenter.Description.Clone();
        parameters.PresentPolicy = PresentPolicy.Immediate;

        Assert.That(presenter.Resize(parameters), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(_layer.DisplaySyncEnabled, Is.False);
            Assert.That(presenter.GetCurrentImage(), Is.SameAs(shown));
        });
    }

    // The window is sized on its own thread, so the size asked for may be an old one.
    [Test]
    public void APresenter_TakesTheSizeTheLayerHas_NotTheOneAskedFor()
    {
        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
        _layer.DrawableSize = new CGSize { Width = 96, Height = 48 };

        Assert.That(presenter.Resize(80, 40), Is.True);

        Assert.That(presenter.NeedsRebuild, Is.False);
        Assert.That((presenter.Width, presenter.Height), Is.EqualTo((96u, 48u)));
        Assert.That(ShowFrame(presenter, Colors.Blue), Is.EqualTo(Colors.Blue));
    }

    // As outputs do when their samples or format change; they leave the presenter to the device it was made on.
    [Test]
    public void ADeviceMadeAnew_ShowsInTheSameLayer()
    {
        for (var i = 0; i < 6; i++)
        {
            var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
            var color = new Color((byte)(i * 40), (byte)0, (byte)255, (byte)255);
            Assert.That(ShowFrame(presenter, color), Is.EqualTo(color), $"device {i}");
            _device = _metal.UpdateDevice(_device.DeviceId);
            Assert.That(presenter.IsDisposed, Is.True);
        }
    }

    // Of the layer's own format it is copied; of another it is drawn, as into windows, whose images take no copies.
    [TestCase(PixelFormat.B8G8R8A8_UNORM)]
    [TestCase(PixelFormat.R8G8B8A8_UNORM)]
    public void APicture_KeepsItsPlacesInTheLayer(PixelFormat format)
    {
        // Each pixel says where it is.
        var pixels = new byte[64 * 64 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)(i / 4 % 64), (byte)(i / 256), 9, 255);
        }

        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
        using var picture = Texture.CreateFrom(_device, new TextureDescription
        {
            Width = 64, Height = 64, Depth = 1, Dimension = TextureDimension.Texture2D, ArrayLayers = 1, MipLevels = 1,
            Format = format, Samples = MSAALevel.None, Usage = TextureUsage.Sampled, ImageAspect = TextureAspects.Color
        }, pixels);
        Assert.That(presenter.SurfaceFormat.Value, Is.EqualTo(PixelFormat.B8G8R8A8_UNORM));
        Prepare(presenter, Colors.Red);
        Assert.That(_device.BeginDraw(), Is.True);
        _device.EndDraw();
        _device.BlitImage(picture, presenter.GetCurrentImage());
        _device.Submit();
        _device.FrameEnded();

        using var image = presenter.GetCurrentImage().ToImage();
        var shown = new byte[pixels.Length];
        Marshal.Copy(image.DataPointer, shown, 0, shown.Length);
        if (format == PixelFormat.R8G8B8A8_UNORM)
        {
            for (var i = 0; i < shown.Length; i += 4)
            {
                (shown[i], shown[i + 2]) = (shown[i + 2], shown[i]);
            }
        }

        Assert.That(shown, Is.EqualTo(pixels));
    }

    // The layer itself is never opaque, so what a window that is leaves see-through would show what is below it.
    [TestCase(false, 255)]
    [TestCase(true, 128)]
    public void AFrame_KeepsItsAlphaOnlyWhereTheWindowComposesWithIt(bool composes, int alpha)
    {
        var parameters = Describe(64, 64);
        parameters.TransparentComposition = composes;
        using var presenter = _device.CreatePresenter(parameters, "layer");

        var shown = ShowFrame(presenter, new Color((byte)64, (byte)32, (byte)16, (byte)128));

        Assert.That(shown, Is.EqualTo(new Color((byte)64, (byte)32, (byte)16, (byte)alpha)));
        Assert.That(IsLayerOpaque(), Is.False);
    }

    [Test]
    public void AWindowThatStartsToComposeWithAlpha_KeepsItsFramesAlpha()
    {
        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");
        var color = new Color((byte)64, (byte)32, (byte)16, (byte)128);
        Assert.That(ShowFrame(presenter, color).A, Is.EqualTo(255));

        var parameters = presenter.Description.Clone();
        parameters.TransparentComposition = true;
        Assert.That(presenter.Resize(parameters), Is.True);

        Assert.That(ShowFrame(presenter, color), Is.EqualTo(color));
        Assert.That(IsLayerOpaque(), Is.False);
    }

    // As windows have it: their images are drawn into alone, so frames are drawn there rather than copied.
    [Test]
    public void ALayerWhoseImagesAreNotCopiedInto_IsDrawnInto()
    {
        _layer.FramebufferOnly = true;
        using var presenter = _device.CreatePresenter(Describe(64, 64), "layer");

        for (var frame = 0; frame < 4; frame++)
        {
            Assert.That(Draw(presenter, Colors.Red), Is.True);
            Assert.That(presenter.Present(), Is.EqualTo(PresenterState.Success));
        }

        _device.DeviceWaitIdle();
        Assert.That(_metal.IsLost, Is.False);
    }

    [Test]
    public void AFormatNoLayerShows_IsRefused()
    {
        var parameters = Describe(64, 64);
        parameters.ImageFormat = Imaging.PixelFormat.R8_UNORM;

        Assert.That(() => _device.CreatePresenter(parameters), Throws.InstanceOf<NotSupportedException>());
    }

    private bool IsLayerOpaque() =>
        NSObject.SendForBoolean((IntPtr)_layer.NativePointer, ObjCRuntime.RegisterSelector("isOpaque"));

    private PresentationParameters Describe(uint width, uint height, MSAALevel samples = MSAALevel.None) =>
        PresentationParameters.SwapchainParameters(width, height, (IntPtr)_layer.NativePointer, samples);

    private Color ShowFrame(GraphicsPresenter presenter, Color color)
    {
        Assert.That(Draw(presenter, color), Is.True);
        using var image = presenter.GetCurrentImage().ToImage();
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer, pixel, 0, pixel.Length);
        Assert.That(presenter.Present(), Is.EqualTo(PresenterState.Success));
        return new Color(pixel[2], pixel[1], pixel[0], pixel[3]);
    }

    private bool Draw(GraphicsPresenter presenter, Color color)
    {
        Prepare(presenter, color);
        Assert.That(_device.BeginDraw(), Is.True);
        _device.EndDraw();
        var hasImage = _device.HasSwapchainImage;
        if (hasImage)
        {
            _device.BlitImage(presenter.RenderTarget.ResolveTexture, presenter.GetCurrentImage());
        }

        _device.Submit();
        _device.FrameEnded();
        return hasImage;
    }

    private void Prepare(GraphicsPresenter presenter, Color color)
    {
        _device.Presenter = presenter;
        _device.ClearColor = color;
        _device.SetRenderTargets(presenter.RenderTarget);
        _device.SetDepthBuffer(presenter.DepthBuffer);
        _device.MSAALevel = presenter.MSAALevel;
    }
}
