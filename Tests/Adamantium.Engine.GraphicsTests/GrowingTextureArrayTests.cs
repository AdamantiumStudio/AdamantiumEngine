using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.GraphicsTests;

[TestFixture]
public class GrowingTextureArrayTests
{
    private const uint Size = 16;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    private static GrowingTextureArray NewArray(IGraphicsDevice device, uint layers, uint maxCapacity = uint.MaxValue,
        uint levels = 1)
    {
        var description = new TextureDescription
        {
            Width = Size,
            Height = Size,
            Depth = 1,
            ArrayLayers = layers,
            MipLevels = levels,
            Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM,
            InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead,
            ImageAspect = TextureAspects.Color,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource,
            Dimension = TextureDimension.Texture2D,
        };
        return new GrowingTextureArray(device, description, maxCapacity);
    }

    private static void Fill(IGraphicsDevice device, ITexture texture, uint layer, byte r, byte g, byte b)
    {
        var pixels = new byte[Size * Size * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = 255;
        }

        using var buffer = Buffer.New(device, pixels, BufferUsageFlags.TransferSrc,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
        texture.TransitionImageLayout(TextureLayout.CopyDestination);
        var vulkan = GpuFixture.Main.DeviceOf(device);
        var commandBuffer = vulkan.BeginSingleTimeCommand();
        var region = new BufferImageCopy
        {
            ImageSubresource = new ImageSubresourceLayers
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                BaseArrayLayer = layer,
                LayerCount = 1,
            },
            ImageExtent = new Extent3D { Width = Size, Height = Size, Depth = 1 },
        };
        commandBuffer.CopyBufferToImage(buffer.GetBuffer(), texture.GetImage(), ImageLayout.TransferDstOptimal, 1, region);
        vulkan.EndSingleTimeCommand(commandBuffer);
        texture.TransitionImageLayout(TextureLayout.ShaderRead);
    }

    private static byte[] FirstPixel(ITexture texture, uint layer)
    {
        using var image = texture.ToImage(layer);
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer, pixel, 0, 4);
        return pixel;
    }

    [Test]
    public void TakingALayerPastTheCapacity_DoublesIt()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var array = NewArray(device, 2);
        var grown = 0;
        array.Grown += (_, _) => grown++;
        var first = array.Texture;

        for (var i = 0; i < 3; i++)
        {
            Assert.That(array.TryAdd(out var layer), Is.True);
            Assert.That(layer, Is.EqualTo((uint)i));
        }

        Assert.That(array.Count, Is.EqualTo(3));
        Assert.That(array.Capacity, Is.EqualTo(4));
        Assert.That(grown, Is.EqualTo(1));
        Assert.That(array.Texture, Is.Not.SameAs(first), "a deeper texture replaces the full one");
    }

    [Test]
    public void TheLayersInUse_SurviveTheGrowth()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var array = NewArray(device, 2);
        array.TryAdd(out _);
        array.TryAdd(out _);
        Fill(device, array.Texture, 0, 255, 0, 0);
        Fill(device, array.Texture, 1, 0, 255, 0);

        array.TryAdd(out _);

        Assert.That(FirstPixel(array.Texture, 0), Is.EqualTo(new byte[] { 255, 0, 0, 255 }));
        Assert.That(FirstPixel(array.Texture, 1), Is.EqualTo(new byte[] { 0, 255, 0, 255 }));
    }

    [Test]
    public void LayersWrittenAsRegions_SurviveTheGrowth()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var array = NewArray(device, 2);
        array.TryAdd(out _);
        array.TryAdd(out _);
        device.UpdateTextureRegions(array.Texture,
        [
            new TextureRegionUpdate(0, 0, 0, 0, Size, Size, Solid(255, 0, 0)),
            new TextureRegionUpdate(1, 0, 0, 0, Size, Size, Solid(0, 0, 255)),
        ]);

        array.TryAdd(out _);

        Assert.That(FirstPixel(array.Texture, 0), Is.EqualTo(new byte[] { 255, 0, 0, 255 }));
        Assert.That(FirstPixel(array.Texture, 1), Is.EqualTo(new byte[] { 0, 0, 255, 255 }));
    }

    private static byte[] Solid(byte r, byte g, byte b)
    {
        var pixels = new byte[Size * Size * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = 255;
        }

        return pixels;
    }

    [Test]
    public void EveryLevel_SurvivesTheGrowth()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var array = NewArray(device, 2, levels: 2);
        array.TryAdd(out _);
        FillLevel(device, array.Texture, 1, [0, 0, 255, 255]);

        array.TryAdd(out _);
        array.TryAdd(out _);

        Assert.That(ReadLevel(device, array.Texture, 1), Is.EqualTo(new byte[] { 0, 0, 255, 255 }));
    }

    private static void FillLevel(IGraphicsDevice device, ITexture texture, uint level, byte[] color)
    {
        var side = Size >> (int)level;
        var pixels = new byte[side * side * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            color.CopyTo(pixels, i);
        }

        using var buffer = Buffer.New(device, pixels, BufferUsageFlags.TransferSrc,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
        var vulkan = GpuFixture.Main.DeviceOf(device);
        var commandBuffer = vulkan.BeginSingleTimeCommand();
        vulkan.InsertImageMemoryBarrier(commandBuffer, texture, 0, AccessFlagBits2.TransferWriteBit,
            ImageLayout.Undefined, ImageLayout.TransferDstOptimal, PipelineStageFlagBits2.TopOfPipeBit,
            PipelineStageFlagBits2.AllTransferBit);
        commandBuffer.CopyBufferToImage(buffer.GetBuffer(), texture.GetImage(), ImageLayout.TransferDstOptimal, 1,
            LevelRegion(level, side));
        vulkan.InsertImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.TransferWriteBit,
            AccessFlagBits2.ShaderReadBit, ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.FragmentShaderBit);
        vulkan.EndSingleTimeCommand(commandBuffer);
    }

    private static byte[] ReadLevel(IGraphicsDevice device, ITexture texture, uint level)
    {
        var side = Size >> (int)level;
        using var buffer = Buffer.New(device, side * side * 4, BufferUsageFlags.TransferDst,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
        var vulkan = GpuFixture.Main.DeviceOf(device);
        var commandBuffer = vulkan.BeginSingleTimeCommand();
        vulkan.InsertImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.TransferReadBit, ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferSrcOptimal,
            PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.AllTransferBit);
        commandBuffer.CopyImageToBuffer(texture.GetImage(), ImageLayout.TransferSrcOptimal, buffer.GetBuffer(), 1,
            LevelRegion(level, side));
        vulkan.InsertImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.TransferReadBit,
            AccessFlagBits2.ShaderReadBit, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.FragmentShaderBit);
        vulkan.EndSingleTimeCommand(commandBuffer);
        var pixels = buffer.GetData<byte>();
        return [pixels[0], pixels[1], pixels[2], pixels[3]];
    }

    private static BufferImageCopy LevelRegion(uint level, uint side)
    {
        return new BufferImageCopy
        {
            ImageSubresource = new ImageSubresourceLayers
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                MipLevel = level,
                BaseArrayLayer = 0,
                LayerCount = 1,
            },
            ImageExtent = new Extent3D { Width = side, Height = side, Depth = 1 },
        };
    }

    [Test]
    public void AtItsLimit_TheArrayStopsTaking()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var array = NewArray(device, 2, maxCapacity: 3);

        Assert.That(array.TryAdd(out _) && array.TryAdd(out _) && array.TryAdd(out _), Is.True);
        Assert.That(array.TryAdd(out _), Is.False);
        Assert.That(array.Capacity, Is.EqualTo(3), "doubling stops at the limit");
    }
}
