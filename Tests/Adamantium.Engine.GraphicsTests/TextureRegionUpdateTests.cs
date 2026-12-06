using System;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

[TestFixture]
public class TextureRegionUpdateTests
{
    private const uint Size = 16;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    private static ITexture NewArray(IGraphicsDevice device)
    {
        var description = new TextureDescription
        {
            Width = Size,
            Height = Size,
            Depth = 1,
            ArrayLayers = 2,
            MipLevels = 2,
            Samples = MSAALevel.None,
            Format = Format.R8G8B8A8_UNORM,
            InitialLayout = ImageLayout.Undefined,
            DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
            ImageType = ImageType._2d,
            ImageAspect = ImageAspectFlagBits.ColorBit,
            Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit | ImageUsageFlagBits.TransferSrcBit,
            Dimension = TextureDimension.Texture2D,
        };
        var black = new byte[Size * Size * 4];
        return device.CreateTextureArray(description, [black, black]);
    }

    private static byte[] Solid(uint width, uint height, byte r, byte g, byte b)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = 255;
        }

        return pixels;
    }

    private static byte[] PixelAt(ITexture texture, uint layer, uint level, int x, int y)
    {
        using var image = texture.ToImage(layer, level);
        var width = Math.Max(1u, Size >> (int)level);
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer + (int)((y * width + x) * 4), pixel, 0, 4);
        return pixel;
    }

    [Test]
    public void ARegionLandsInItsLayerAndLeavesTheRestAlone()
    {
        var device = GpuFixture.CreateRenderDevice();
        var array = NewArray(device);

        device.UpdateTextureRegions(array, [new TextureRegionUpdate(1, 0, 4, 6, 2, 3, Solid(2, 3, 255, 0, 0))]);

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(array, 1, 0, 4, 6), Is.EqualTo(new byte[] { 255, 0, 0, 255 }));
            Assert.That(PixelAt(array, 1, 0, 5, 8), Is.EqualTo(new byte[] { 255, 0, 0, 255 }));
            Assert.That(PixelAt(array, 1, 0, 6, 6), Is.EqualTo(new byte[] { 0, 0, 0, 0 }), "right of the region");
            Assert.That(PixelAt(array, 1, 0, 4, 9), Is.EqualTo(new byte[] { 0, 0, 0, 0 }), "below the region");
            Assert.That(PixelAt(array, 0, 0, 4, 6), Is.EqualTo(new byte[] { 0, 0, 0, 0 }), "the other layer");
            Assert.That(array.ImageLayout, Is.EqualTo(ImageLayout.ShaderReadOnlyOptimal), "ready to sample again");
        });
        array.Dispose();
    }

    [Test]
    public void SeveralRegionsAndLevelsGoInOneCall()
    {
        var device = GpuFixture.CreateRenderDevice();
        var array = NewArray(device);

        device.UpdateTextureRegions(array,
        [
            new TextureRegionUpdate(0, 0, 0, 0, 1, 1, Solid(1, 1, 0, 255, 0)),
            new TextureRegionUpdate(0, 1, 0, 0, Size / 2, Size / 2, Solid(Size / 2, Size / 2, 0, 0, 255)),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(array, 0, 0, 0, 0), Is.EqualTo(new byte[] { 0, 255, 0, 255 }));
            Assert.That(PixelAt(array, 0, 1, 7, 7), Is.EqualTo(new byte[] { 0, 0, 255, 255 }));
        });
        array.Dispose();
    }

    // UploadFrameTexture, recorded in a frame outside its rendering, as a scene-light drawing readies its textures.
    private static void UploadInAFrame(IGraphicsDevice device, ITexture texture, TextureRegionUpdate[] regions)
    {
        var prms = new PresentationParameters(PresenterType.RenderTarget, 16, 16, IntPtr.Zero);
        using var presenter = GraphicsPresenter.Create(device, prms, "frame_texture");
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.MSAALevel = presenter.MSAALevel;
        device.Presenter = presenter;
        var before = VulkanInstance.RecentValidationMessages.ToArray();
        Assert.That(device.BeginDraw(beforeRenderPass: _ => device.UploadFrameTexture(texture, regions)), Is.True);
        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
        Assert.That(VulkanInstance.RecentValidationMessages.Except(before), Is.Empty, "no validation error");
    }

    [Test]
    public void AFrameRegionLeavesTheRestWholeWhateverLayoutTheTextureIsIn()
    {
        var device = GpuFixture.CreateRenderDevice();
        var array = NewArray(device);
        // Out of the sampled layout, as a copy or a general use leaves it.
        array.TransitionImageLayout(ImageLayout.General);

        UploadInAFrame(device, array, [new TextureRegionUpdate(1, 0, 4, 6, 2, 3, Solid(2, 3, 255, 0, 0))]);

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(array, 1, 0, 4, 6), Is.EqualTo(new byte[] { 255, 0, 0, 255 }));
            Assert.That(PixelAt(array, 1, 0, 6, 6), Is.EqualTo(new byte[] { 0, 0, 0, 0 }), "right of the region");
            Assert.That(PixelAt(array, 0, 0, 4, 6), Is.EqualTo(new byte[] { 0, 0, 0, 0 }), "the other layer");
            Assert.That(array.ImageLayout, Is.EqualTo(ImageLayout.ShaderReadOnlyOptimal), "ready to sample again");
        });
        array.Dispose();
    }

    // A texel not a power of two in size: every region's copy starts at a multiple of the texel, not of 16 alone.
    [TestCase(Format.R32G32B32_SFLOAT, 12u)]
    [TestCase(Format.R16G16B16_SFLOAT, 6u)]
    [TestCase(Format.R8G8B8_UNORM, 3u)]
    public void FrameRegionsOfATexelNotAPowerOfTwoLandWhereTheyBelong(Format format, uint texel)
    {
        var device = GpuFixture.CreateRenderDevice();
        device.Adapter.Adapter.GetPhysicalDeviceFormatProperties(format, out var properties);
        const FormatFeatureFlagBits needed = FormatFeatureFlagBits.SampledImageBit | FormatFeatureFlagBits.TransferDstBit
                                             | FormatFeatureFlagBits.TransferSrcBit;
        Assume.That((properties.OptimalTilingFeatures & needed) == needed, $"this device keeps no {format} textures");
        var texture = device.CreateTextureArray(new TextureDescription
        {
            Width = Size,
            Height = Size,
            Depth = 1,
            ArrayLayers = 1,
            MipLevels = 1,
            Samples = MSAALevel.None,
            Format = format,
            InitialLayout = ImageLayout.Undefined,
            DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
            ImageType = ImageType._2d,
            ImageAspect = ImageAspectFlagBits.ColorBit,
            Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit | ImageUsageFlagBits.TransferSrcBit,
            Dimension = TextureDimension.Texture2D,
        }, [new byte[Size * Size * texel]]);

        // One texel first, so the second region's start - a texel on, rounded up - is no multiple of 16 alone.
        UploadInAFrame(device, texture,
        [
            new TextureRegionUpdate(0, 0, 0, 0, 1, 1, Texels(1, texel, 10)),
            new TextureRegionUpdate(0, 0, 2, 2, 3, 1, Texels(3, texel, 40)),
        ]);

        using var image = texture.ToImage(0, 0);
        var bytes = new byte[Size * Size * texel];
        Marshal.Copy(image.DataPointer, bytes, 0, bytes.Length);
        byte[] At(int x, int y) => bytes.AsSpan((int)((y * Size + x) * texel), (int)texel).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(At(0, 0), Is.EqualTo(Texels(1, texel, 10)));
            Assert.That(At(2, 2), Is.EqualTo(Texels(1, texel, 40)));
            Assert.That(At(4, 2), Is.EqualTo(Texels(1, texel, 40)));
            Assert.That(At(5, 2), Is.EqualTo(new byte[texel]), "right of the region");
        });
        texture.Dispose();
    }

    // count texels, each the bytes first, first + 1, ... - a texel's bytes told apart, so one shifted shows.
    private static byte[] Texels(uint count, uint texel, byte first)
    {
        var bytes = new byte[count * texel];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(first + i % texel);
        }

        return bytes;
    }

    [Test]
    public void ARegionThatDoesNotFitIsRefused()
    {
        var device = GpuFixture.CreateRenderDevice();
        var array = NewArray(device);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => device.UpdateTextureRegions(array,
                [new TextureRegionUpdate(0, 1, 6, 0, 4, 1, Solid(4, 1, 1, 1, 1))]), "past the edge of level 1 (8 wide)");
            Assert.Throws<ArgumentOutOfRangeException>(() => device.UpdateTextureRegions(array,
                [new TextureRegionUpdate(2, 0, 0, 0, 1, 1, Solid(1, 1, 1, 1, 1))]), "a third layer of two");
            Assert.Throws<ArgumentException>(() => device.UpdateTextureRegions(array,
                [new TextureRegionUpdate(0, 0, 0, 0, 2, 2, Solid(1, 1, 1, 1, 1))]), "too few bytes");
            Assert.Throws<ArgumentException>(() => device.UpdateTextureRegions(((Texture)array).GetLevelTexture(1),
                [new TextureRegionUpdate(0, 0, 0, 0, 1, 1, Solid(1, 1, 1, 1, 1))]), "a view of one level");
        });
        array.Dispose();

        var compressed = device.CreateTextureArray(new TextureDescription
        {
            Width = Size,
            Height = Size,
            Depth = 1,
            ArrayLayers = 1,
            MipLevels = 1,
            Samples = MSAALevel.None,
            Format = Format.BC1_RGBA_UNORM_BLOCK,
            InitialLayout = ImageLayout.Undefined,
            DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
            ImageType = ImageType._2d,
            ImageAspect = ImageAspectFlagBits.ColorBit,
            Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit,
            Dimension = TextureDimension.Texture2D,
        }, [new byte[Size * Size / 2]]);
        Assert.Throws<NotSupportedException>(() => device.UpdateTextureRegions(compressed,
            [new TextureRegionUpdate(0, 0, 2, 2, 3, 1, new byte[24])]), "texels of a compressed texture");
        compressed.Dispose();
    }
}
