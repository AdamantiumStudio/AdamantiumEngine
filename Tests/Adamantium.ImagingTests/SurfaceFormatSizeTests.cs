using System;
using Adamantium.Imaging;
using NUnit.Framework;

namespace Adamantium.ImagingTests;

[TestFixture]
public class SurfaceFormatSizeTests
{
    [TestCase(TexelFormat.R8_UNORM, 8)]
    [TestCase(TexelFormat.R8G8B8_UNORM, 24)]
    [TestCase(TexelFormat.R8G8B8A8_UNORM, 32)]
    [TestCase(TexelFormat.B8G8R8A8_SRGB, 32)]
    [TestCase(TexelFormat.R16G16B16A16_SFLOAT, 64)]
    [TestCase(TexelFormat.R32G32B32_SFLOAT, 96)]
    [TestCase(TexelFormat.R64G64B64A64_SFLOAT, 256)]
    [TestCase(TexelFormat.R5G6B5_UNORM_PACK16, 16)]
    [TestCase(TexelFormat.A2B10G10R10_UNORM_PACK32, 32)]
    [TestCase(TexelFormat.B10G11R11_UFLOAT_PACK32, 32)]
    [TestCase(TexelFormat.E5B9G9R9_UFLOAT_PACK32, 32)]
    [TestCase(TexelFormat.R10X6G10X6_UNORM_2PACK16, 32)]
    [TestCase(TexelFormat.R12X4G12X4B12X4A12X4_UNORM_4PACK16, 64)]
    [TestCase(TexelFormat.D16_UNORM, 16)]
    [TestCase(TexelFormat.X8_D24_UNORM_PACK32, 32)]
    [TestCase(TexelFormat.D24_UNORM_S8_UINT, 32)]
    [TestCase(TexelFormat.D32_SFLOAT_S8_UINT, 40)]
    [TestCase(TexelFormat.S8_UINT, 8)]
    [TestCase(TexelFormat.G8B8G8R8_422_UNORM, 32)]
    [TestCase(TexelFormat.BC1_RGBA_UNORM_BLOCK, 64)]
    [TestCase(TexelFormat.BC3_UNORM_BLOCK, 128)]
    [TestCase(TexelFormat.BC7_SRGB_BLOCK, 128)]
    [TestCase(TexelFormat.ASTC_8x8_UNORM_BLOCK, 128)]
    [TestCase(TexelFormat.A8_UNORM, 8)]
    [TestCase(TexelFormat.G8_B8R8_2PLANE_420_UNORM, 0)]
    [TestCase(TexelFormat.UNDEFINED, 0)]
    public void AFormat_TakesTheBitsItsNameSays(TexelFormat format, int bits)
    {
        Assert.That(((SurfaceFormat)format).SizeInBits, Is.EqualTo(bits));
    }

    [Test]
    public void AFormatNumberWithNoName_HasNoSize()
    {
        Assert.That(((SurfaceFormat)(TexelFormat)1000999000).SizeInBits, Is.Zero);
    }

    [TestCase(TexelFormat.R8G8B8A8_UNORM, 3u, 3u, 36L)]
    [TestCase(TexelFormat.BC3_UNORM_BLOCK, 256u, 256u, 65536L)]
    [TestCase(TexelFormat.BC1_RGB_UNORM_BLOCK, 5u, 5u, 32L)]
    [TestCase(TexelFormat.ASTC_8x8_UNORM_BLOCK, 9u, 8u, 32L)]
    [TestCase(TexelFormat.G8_B8R8_2PLANE_420_UNORM, 4u, 4u, 0L)]
    public void AnImage_TakesWholeBlocks(TexelFormat format, uint width, uint height, long bytes)
    {
        Assert.That(((SurfaceFormat)format).SizeInBytesOf(width, height), Is.EqualTo(bytes));
    }

    [Test]
    public void EveryFormat_HasASizeOrIsStoredInPlanes()
    {
        foreach (var format in Enum.GetValues<TexelFormat>())
        {
            var surface = (SurfaceFormat)format;
            Assert.That(surface.SizeInBits > 0 || format == TexelFormat.UNDEFINED || format.ToString().Contains("PLANE"),
                $"{format} has no size");
        }
    }
}
