using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>Textures on Metal, which ends the process over one it does not support.</summary>
[TestFixture]
public class TextureTests
{
    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();
    }

    [TearDown]
    public void CloseCard() => _metal?.Dispose();

    [Test]
    public void ATextureNoCardOfMetalHas_IsRefused()
    {
        var plain = Describe(8, 8);

        Assert.Multiple(() =>
        {
            Assert.That(() => Texture.New(_device, plain with { Width = 100_000 }), RefusesIt());
            Assert.That(() => Texture.New(_device, plain with { ArrayLayers = 100_000 }), RefusesIt());
            Assert.That(() => Texture.New(_device, plain with
            {
                Dimension = TextureDimension.Texture3D, Depth = 4096
            }), RefusesIt());
            Assert.That(() => Texture.New(_device, plain with { Format = PixelFormat.R32G32B32_SFLOAT }), RefusesIt());
            Assert.That(() => Texture.New(_device, plain with { Width = 0 }), Throws.ArgumentException);
            Assert.That(() => Texture.New(_device, plain with { MipLevels = 5 }), Throws.ArgumentException);
            Assert.That(() => Texture.New(_device, plain with
            {
                Dimension = TextureDimension.TextureCube, ArrayLayers = 4
            }), Throws.ArgumentException);
            Assert.That(() => Texture.New(_device, plain with
            {
                Dimension = TextureDimension.TextureCube, ArrayLayers = 6, Height = 4
            }), Throws.ArgumentException);
            Assert.That(() => Texture.New(_device, plain with
            {
                Dimension = TextureDimension.Texture1D, Height = 1, MipLevels = 2
            }), RefusesIt());
            Assert.That(() => Texture.New(_device, plain with { Samples = MSAALevel.X4, MipLevels = 2 }), RefusesIt());
        });
    }

    // An image holds one slice: more of them would be written past its memory.
    [Test]
    public void AVolumeReadBack_IsItsFirstSlice()
    {
        var pixels = Enumerable.Range(0, 4 * 4 * 8 * 4).Select(i => (byte)(1 + i / 64)).ToArray();
        using var volume = Texture.CreateFrom(_device, Describe(4, 4) with
        {
            Dimension = TextureDimension.Texture3D, Depth = 8
        }, pixels);

        using var image = volume.ToImage();
        var read = new byte[image.TotalSizeInBytes];
        Marshal.Copy(image.DataPointer, read, 0, read.Length);

        Assert.That(read, Has.Length.EqualTo(64).And.All.EqualTo((byte)1));
        Assert.That(() => _device.DescriptorManager.TextureIndex(volume), RefusesIt());
    }

    [Test]
    public void Textures_MadeAndReadOnManyThreads_KeepTheirOwnPixels()
    {
        Parallel.For(0, 400, i =>
        {
            var pixels = new byte[16 * 16 * 4];
            Array.Fill(pixels, (byte)i);
            using var texture = Texture.CreateFrom(_device, Describe(16, 16), pixels);
            using var image = texture.ToImage();
            var read = new byte[pixels.Length];
            Marshal.Copy(image.DataPointer, read, 0, read.Length);
            Assert.That(read, Is.EqualTo(pixels));
        });
    }

    [Test]
    public void ALevelMadeFromTheOneAbove_IsItsAverage()
    {
        // Columns of 0 and 200 side by side.
        var pixels = Enumerable.Range(0, 4 * 4 * 4).Select(i => (byte)(i / 4 % 2 * 200)).ToArray();
        using var texture = Texture.CreateFrom(_device, Describe(4, 4) with { MipLevels = 3 }, pixels);

        using var smaller = texture.ToImage(0, 1);

        var made = new byte[2 * 2 * 4];
        Marshal.Copy(smaller.DataPointer, made, 0, made.Length);
        Assert.That(made, Is.All.InRange((byte)99, (byte)101));
    }

    internal static Color ReadPixel(Image image)
    {
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer, pixel, 0, pixel.Length);
        return new Color(pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    private static NUnit.Framework.Constraints.Constraint RefusesIt() => Throws.InstanceOf<NotSupportedException>();

    internal static TextureDescription Describe(uint width, uint height) => new()
    {
        Width = width, Height = height, Depth = 1, Dimension = TextureDimension.Texture2D, ArrayLayers = 1,
        MipLevels = 1, Format = SurfaceFormat.R8G8B8A8.UNorm, Samples = MSAALevel.None, Usage = TextureUsage.Sampled,
        ImageAspect = TextureAspects.Color
    };
}
