using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A sampler's neutral description is the sampler Vulkan is asked for.</summary>
[TestFixture]
public class SamplerDescriptionTests
{
    [Test]
    public void TheDescription_IsWhatVulkanMakesTheSamplerWith()
    {
        var info = SamplerStates.PixelatedClampToEdge.Description.ToSamplerCreateInfo();

        Assert.Multiple(() =>
        {
            Assert.That(info.MagFilter, Is.EqualTo(Filter.Nearest));
            Assert.That(info.MinFilter, Is.EqualTo(Filter.Linear));
            Assert.That(info.MipmapMode, Is.EqualTo(SamplerMipmapMode.Linear));
            Assert.That(info.AddressModeU, Is.EqualTo(SamplerAddressMode.ClampToEdge));
            Assert.That(info.AddressModeV, Is.EqualTo(SamplerAddressMode.ClampToEdge));
            Assert.That(info.AddressModeW, Is.EqualTo(SamplerAddressMode.ClampToEdge));
            Assert.That((bool)info.AnisotropyEnable, Is.False);
            Assert.That(info.CompareOp, Is.EqualTo(CompareOp.Always));
            Assert.That(info.BorderColor, Is.EqualTo(BorderColor.IntOpaqueWhite));
            Assert.That(info.MaxLod, Is.EqualTo(32f), "every level of a texture is read");
        });
    }

    [Test]
    public void EqualDescriptions_ShareOneSampler()
    {
        var one = SamplerState.New("One", SamplerStates.LinearRepeat.Description with { });
        var other = SamplerState.New("Other", SamplerStates.LinearRepeat.Description with { });

        Assert.Multiple(() =>
        {
            Assert.That(SamplerOf(one), Is.EqualTo(SamplerOf(other)));
            Assert.That(SamplerOf(one), Is.Not.EqualTo(SamplerOf(SamplerStates.LinearClampToEdge)));
        });
    }

    private static object SamplerOf(SamplerState state) =>
        GpuFixture.Main.DescriptorManager is IDescriptorHeapManager heap
            ? heap.GetOrAllocateSamplerOffset(state)
            : ((DescriptorSetManager)GpuFixture.Main.DescriptorManager).SamplerOf(state);
}
