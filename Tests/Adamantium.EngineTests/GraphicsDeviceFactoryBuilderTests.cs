using System;
using System.Threading.Tasks;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The device factory comes from the first back end given that runs on this platform.</summary>
[TestFixture]
public class GraphicsDeviceFactoryBuilderTests
{
    [Test]
    public void TheFirstBackEndThatRuns_MakesTheFactory()
    {
        var metal = new TestBackend("Metal", false);
        var vulkan = new TestBackend("Vulkan", true);
        var webGpu = new TestBackend("WebGPU", true);

        var factory = GraphicsDeviceFactory.Create().With(metal).With(vulkan).With(webGpu).Build();

        Assert.Multiple(() =>
        {
            Assert.That(factory, Is.InstanceOf<DevicelessFactory>());
            Assert.That(metal.FactoriesMade, Is.EqualTo(0));
            Assert.That(vulkan.FactoriesMade, Is.EqualTo(1));
            Assert.That(webGpu.FactoriesMade, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task WaitedFor_TheFactoryIsTheSameBackEnds()
    {
        var vulkan = new TestBackend("Vulkan", true);

        var factory = await GraphicsDeviceFactory.Create().WithWebGpuBackend().With(vulkan).BuildAsync();

        Assert.Multiple(() =>
        {
            Assert.That(factory, Is.InstanceOf<DevicelessFactory>(), "WebGPU runs in a browser alone");
            Assert.That(vulkan.FactoriesMade, Is.EqualTo(1));
        });
    }

    [Test]
    public void WhenNoBackEndRuns_TheErrorNamesThoseGiven()
    {
        var builder = GraphicsDeviceFactory.Create().With(new TestBackend("Metal", false))
            .With(new TestBackend("WebGPU", false));

        var error = Assert.Throws<NotSupportedException>(() => builder.Build());

        Assert.That(error.Message, Does.Contain("Metal, WebGPU"));
    }

    [Test]
    public void ABackEndByItsKind_IsTheOneNamed()
    {
        var builder = GraphicsDeviceFactory.Create().WithBackend(GraphicsBackendKind.WebGpu);

        var error = Assert.Throws<NotSupportedException>(() => builder.Build(), "WebGPU runs in a browser alone");

        Assert.That(error.Message, Does.EndWith(": WebGPU"));
    }

    [Test]
    public void AKindOfNoBackEnd_IsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GraphicsDeviceFactory.Create().WithBackend((GraphicsBackendKind)7));

    [Test]
    public void WithoutBackEnds_NothingIsBuilt()
    {
        var error = Assert.Throws<NotSupportedException>(() => GraphicsDeviceFactory.Create().Build());

        Assert.That(error.Message, Does.Contain("No graphics back end"));
    }
}
