using System;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using static Adamantium.Engine.GraphicsTests.TextureWithSamplerTests;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>
/// Video frames as decoders give them - NV12, Y' in one plane and CbCr of each 2 by 2 pixels in the other - go through a
/// shared surface as they are: written region by region, copied by the consumer plane by plane, and sampled as RGB
/// through the surface's Y'CbCr conversion, which its descriptor carries.
/// </summary>
[TestFixture]
public class SharedSurfaceNv12Tests
{
    private const uint Size = Cell;

    private static readonly YCbCrConversion Bt709 =
        new(PixelFormat.G8_B8R8_2PLANE_420_UNORM, YCbCrMatrix.Bt709, YCbCrRange.Limited);

    [SetUp]
    public void NeedsYCbCr()
    {
        if (!GpuFixture.Main.GraphicsAdapter.SupportsYCbCrConversion)
        {
            Assert.Ignore("The GPU turns no Y'CbCr texture to RGB.");
        }
    }

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    // The whole of the first frame red; of the next, two regions written at once - the left half of the top half and the
    // bottom half - green, the rest left as it was.
    [Test]
    public void WrittenFrames_AreCopied_AndReadAsTheirColors_RegionByRegion()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, Bt709);
        using var taken = SharedSurface.Import(device, surface.Descriptor);

        Assert.That(surface.WriteRegions(device, [Red(0, 0, Size, Size)], 1), Is.True);
        device.DeviceWaitIdle();
        CopyNewest(device, taken);
        using var first = DrawCells(device, taken.FrameCopy);

        Assert.That(surface.WriteRegions(device,
            [Green(0, 0, Size / 2, Size / 2), Green(0, (int)Size / 2, Size, Size / 2)], 2), Is.True);
        device.DeviceWaitIdle();
        CopyNewest(device, taken);
        using var second = DrawCells(device, taken.FrameCopy);

        Assert.Multiple(() =>
        {
            Assert.That(taken.YCbCrConversion, Is.EqualTo(Bt709), "the consumer samples through the producer's conversion");
            AssertColor(PixelOf(first, 1, 0), 255, 0, 0, "the first frame");
            AssertColor(PixelOf(second, 1, 0, 0.25, 0.25), 0, 255, 0, "the second's first region");
            AssertColor(PixelOf(second, 1, 0, 0.25, 0.75), 0, 255, 0, "its second region, lower down");
            AssertColor(PixelOf(second, 1, 0, 0.75, 0.75), 0, 255, 0, "its second region, to the right");
            AssertColor(PixelOf(second, 1, 0, 0.75, 0.25), 255, 0, 0, "the rest of it, as it was");
        });
    }

    // A surface shared through handles, imported in its own right: its descriptor alone says how it is sampled.
    [Test]
    public void AnExportedSurface_IsImported_WithTheConversionItsDescriptorCarries()
    {
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(SharedSurface.CanExport(device) && SharedSurface.CanImport(device), "the device shares no surface");
        var conversion = new YCbCrConversion(PixelFormat.G8_B8R8_2PLANE_420_UNORM, YCbCrMatrix.Bt601, YCbCrRange.Full);
        using var surface = SharedSurface.CreateExportable(device, Size, Size, conversion);
        using var imported = SharedSurface.Import(device, surface.Descriptor);

        // Green of BT.601 in all the values.
        surface.WriteRegions(device, [new TextureRegionUpdate(0, 0, 0, 0, Size, Size, Nv12Pixels(Size, Size, 150, 43, 21))], 1);
        device.DeviceWaitIdle();
        CopyNewest(device, imported);
        using var image = DrawCells(device, imported.FrameCopy);

        Assert.Multiple(() =>
        {
            Assert.That(surface.Descriptor.YCbCrMatrix, Is.EqualTo(YCbCrMatrix.Bt601));
            Assert.That(surface.Descriptor.YCbCrRange, Is.EqualTo(YCbCrRange.Full));
            Assert.That(imported.YCbCrConversion, Is.EqualTo(conversion));
            AssertColor(PixelOf(image, 1, 0), 0, 255, 0, "the frame, through the imported conversion");
        });
    }

    [Test]
    public void WhatNv12DoesNotTake_IsRefused()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, Bt709);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => SharedSurface.CreateInDevice(device, Size, Size,
                (SurfaceFormat)PixelFormat.G8_B8R8_2PLANE_420_UNORM), "a surface of planes without its conversion");
            Assert.Throws<ArgumentException>(() => surface.WriteRegions(device, [Red(1, 0, 2, 2)], 1),
                "a region of an odd edge: its color is one to 2 by 2 pixels");
            Assert.Throws<ArgumentException>(() => surface.WriteRegions(device,
                [new TextureRegionUpdate(0, 0, 0, 0, 2, 2, new byte[4])], 1), "Y' alone, no CbCr");
            Assert.Throws<NotSupportedException>(() => device.UpdateTextureRegions(surface, [Red(0, 0, 2, 2)]),
                "regions written as one color plane");
            Assert.Throws<NotSupportedException>(
                () => _ = new HostMemorySurfaceProducer(GpuFixture.Main.DeviceOf(device),
                    new RecordingSurfaceConsumer(), PixelFormat.G8_B8R8_2PLANE_420_UNORM),
                "frames through memory of the process");
            Assert.Throws<NotSupportedException>(() => _ = new SharedSurfaceProducer(new RecordingSurfaceConsumer(),
                PixelFormat.G8_B8R8_2PLANE_420_UNORM), "frames drawn into it");
            Assert.Throws<NotSupportedException>(() => SharedSurface.CreateInDevice(device, Size - 1, Size, Bt709).Dispose(),
                "a surface of an odd width: its color is half as wide");
        });
    }

    // Red and green of BT.709 in television's range.
    private static TextureRegionUpdate Red(int x, int y, uint width, uint height) =>
        new(0, 0, x, y, width, height, Nv12Pixels(width, height, 63, 102, 240));

    private static TextureRegionUpdate Green(int x, int y, uint width, uint height) =>
        new(0, 0, x, y, width, height, Nv12Pixels(width, height, 173, 42, 26));

    private static void CopyNewest(IGraphicsDevice device, SharedSurface surface)
    {
        using var presenter = device.CreatePresenter(
            new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero), "shared_surface_nv12");
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;
        Assert.That(device.BeginDraw(beforeRenderPass: () => surface.CopyNewestFrame(device)), Is.True);
        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
    }
}
