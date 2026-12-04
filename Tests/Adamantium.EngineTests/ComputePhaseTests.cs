using Adamantium.Core;
using Adamantium.ECS;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The compute phase with no graphics card: a compute service gets no device and loads without one; one that
/// fails its compute is put to sleep when it sleeps on a failed update, and fails the frame when it does not.</summary>
[TestFixture]
public class ComputePhaseTests
{
    private TestUniverse _universe;
    private EntityWorld _world;

    [SetUp]
    public void MakeWorld()
    {
        _universe = new TestUniverse();
        _world = _universe.EntityWorld;
    }

    [Test]
    public void AComputeServiceWithNoCard_LoadsWithNoDevice()
    {
        var service = new FailingComputeService(_world, true);

        Assert.That(service.LoadContent, Throws.Nothing);
        Assert.That(service.GraphicsDevice, Is.Null);
    }

    [Test]
    public void AFailingComputeService_IsPutToSleep_WhenItSleepsOnAFailedUpdate()
    {
        var service = new FailingComputeService(_world, true);
        _world.AddService(service);
        _world.ForceUpdate();
        _universe.Settle();

        Assert.That(() => _world.ServiceManager.Compute(default(AppTime)), Throws.Nothing);
        Assert.That(service.IsActive, Is.False);
    }

    [Test]
    public void AFailingComputeService_FailsTheFrame_WhenItDoesNotSleep()
    {
        var service = new FailingComputeService(_world, false);
        _world.AddService(service);
        _world.ForceUpdate();
        _universe.Settle();

        Assert.That(() => _world.ServiceManager.Compute(default(AppTime)), Throws.InvalidOperationException);
        Assert.That(service.IsActive, Is.True);
    }
}
