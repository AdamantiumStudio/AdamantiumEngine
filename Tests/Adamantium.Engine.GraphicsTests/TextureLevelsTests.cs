using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A texture made of its first level's pixels with levels below it has them made from the first, as a
/// picture's are: each texel the average of the four above it.</summary>
[TestFixture]
public class TextureLevelsTests
{
    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public async Task ATextureOfPixels_WithLevels_HasThemMadeFromTheFirst()
    {
        const uint side = 4;
        var device = GpuFixture.CreateRenderDevice();
        // Red rising across the row, green falling: the last level is their average.
        var pixels = new byte[side * side * 4];
        for (var texel = 0; texel < side * side; texel++)
        {
            pixels[texel * 4] = (byte)(texel * 16);
            pixels[texel * 4 + 1] = (byte)(255 - texel * 16);
            pixels[texel * 4 + 3] = 255;
        }

        using var texture = Texture.CreateFrom(device, new TextureDescription
        {
            Width = side, Height = side, Depth = 1, ArrayLayers = 1, MipLevels = 3, Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM, InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead,
            ImageAspect = TextureAspects.Color, Dimension = TextureDimension.Texture2D,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDestination
        }, pixels);

        byte[] Texel(uint level, int at)
        {
            using var image = texture.ToImage(0, level);
            var texel = new byte[4];
            Marshal.Copy(image.DataPointer + at * 4, texel, 0, 4);
            return texel;
        }

        var last = Texel(2, 0);
        using var later = await texture.ToImageAsync(level: 2);
        Assert.Multiple(() =>
        {
            Assert.That(Marshal.ReadInt32(later.DataPointer), Is.EqualTo(BitConverter.ToInt32(last)), "read later");
            Assert.That(Texel(0, 5), Is.EqualTo(new byte[] { 80, 175, 0, 255 }), "the first level as given");
            Assert.That((int)last[0], Is.EqualTo(120).Within(2), "red, averaged");
            Assert.That((int)last[1], Is.EqualTo(135).Within(2), "green, averaged");
            Assert.That(last[3], Is.EqualTo(255));
            Assert.That(texture.Layout, Is.EqualTo(TextureLayout.ShaderRead), "ready to sample");
        });
    }
}
