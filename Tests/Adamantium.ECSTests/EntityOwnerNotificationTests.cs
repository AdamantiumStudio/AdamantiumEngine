using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>An entity tells of its owner changing as of its other properties: a binding to it follows the entity hung
/// under another and taken off again.</summary>
[TestFixture]
public class EntityOwnerNotificationTests
{
    [Test]
    public void HungUnderAnotherAndTakenOff_TheEntityTellsOfItsOwnerEachTime()
    {
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        var model = new Entity(null, "Model");
        var light = new Entity(null, "Light");
        world.EntityManager.AddEntity(model);
        world.EntityManager.AddEntity(light);
        world.ForceUpdate();
        List<string> told = [];
        light.PropertyChanged += (_, change) => told.Add(change.PropertyName);

        world.EntityManager.SetOwner(light, model);
        var hung = told.FindAll(name => name == nameof(Entity.Owner)).Count;
        world.EntityManager.RemoveOwner(light);
        var takenOff = told.FindAll(name => name == nameof(Entity.Owner)).Count;

        Assert.Multiple(() =>
        {
            Assert.That(hung, Is.EqualTo(1), "hung under the model");
            Assert.That(takenOff, Is.EqualTo(2), "taken off it again");
        });
    }
}
