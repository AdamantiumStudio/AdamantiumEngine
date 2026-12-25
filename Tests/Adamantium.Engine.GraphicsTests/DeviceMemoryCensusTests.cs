using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

[TestFixture]
public class DeviceMemoryCensusTests
{
    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    private static TextureDescription Layers(uint layers) => new()
    {
        Width = 64,
        Height = 64,
        Depth = 1,
        ArrayLayers = layers,
        MipLevels = 1,
        Samples = MSAALevel.None,
        Format = PixelFormat.R8G8B8A8_UNORM,
        InitialLayout = TextureLayout.Undefined,
        DesiredImageLayout = TextureLayout.ShaderRead,
        ImageAspect = TextureAspects.Color,
        Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
        Dimension = TextureDimension.Texture2D,
    };

    [Test]
    public void ATexture_IsCountedWithWhatItHolds_AndLeavesWithItsDisposal()
    {
        var device = GpuFixture.CreateRenderDevice();
        var before = DeviceMemoryCensus.Take(GpuFixture.Main);
        var imagesBefore = GpuFixture.Main.ImageBytes;

        var texture = Texture.New(device, Layers(4), "Census probe");
        var held = DeviceMemoryCensus.Take(GpuFixture.Main);

        Assert.That(texture.DeviceMemoryBytes, Is.GreaterThanOrEqualTo(64UL * 64 * 4 * 4), "four layers of 64x64 RGBA");
        Assert.That(held.TotalBytes - before.TotalBytes, Is.EqualTo(texture.DeviceMemoryBytes));
        Assert.That(GpuFixture.Main.ImageBytes - imagesBefore, Is.EqualTo((long)texture.DeviceMemoryBytes),
            "the allocation is counted where it is made");
        Assert.That(held.Report(), Does.Contain("'Census probe' 64x64 [4] R8G8B8A8_UNORM"));

        texture.Dispose();
        texture.Dispose();
        Assert.That(DeviceMemoryCensus.Take(GpuFixture.Main).TotalBytes, Is.EqualTo(before.TotalBytes));
        Assert.That(GpuFixture.Main.ImageBytes, Is.EqualTo(imagesBefore), "and uncounted once, however often disposed");
    }

    [Test]
    public void TheCardsMemoryTheProcessHolds_IsToldByTheDriver_AndGrowsWithABigTexture()
    {
        var device = GpuFixture.CreateRenderDevice();
        var before = device.DeviceMemoryBytes;
        var big = Layers(16) with { Width = 1024, Height = 1024 };

        var texture = Texture.New(device, big, "Memory probe");
        var held = device.DeviceMemoryBytes;
        texture.Dispose();

        Assert.That(before, Is.GreaterThan(0UL));
        Assert.That(held - before, Is.GreaterThanOrEqualTo(texture.TotalSizeInBytes / 2), "sixteen layers of 1024x1024");
        Assert.That(device.DeviceMemoryBudgetBytes, Is.GreaterThan(held), "the system leaves the process room");
    }
}
