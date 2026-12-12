using Adamantium.Core.DependencyInjection;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A service taken out of the world ends its processors' part in it, as detaching each would: what they show or
/// hold through it lets go - the scene's controls of an output gone, say.</summary>
[TestFixture]
public class ServiceRemovalTests
{
    [Test]
    public void AServiceTakenOut_DetachesItsProcessors()
    {
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        var service = new ToolsService(world);
        world.AddServices(service);
        world.ForceUpdate();
        var first = new DetachTellingProcessor();
        var second = new DetachTellingProcessor();
        service.AttachProcessor(first);
        service.AttachProcessor(second);

        world.RemoveService(service);
        world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(first.Detached && second.Detached, Is.True);
            Assert.That(service.Processors, Is.Empty);
        });
    }

    private sealed class DetachTellingProcessor : EntityProcessor<EntityService>
    {
        public bool Detached { get; private set; }

        public override bool AllowsMultiple => true;

        protected override void OnDetached()
        {
            Detached = true;
            base.OnDetached();
        }
    }
}
