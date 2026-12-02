using Adamantium.ECS;
using Adamantium.ECS.Components;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A scene shows one skybox at a time: enabling one disables the scene's others.</summary>
[TestFixture]
public class SkyboxTests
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
    public void ASkyboxEnabled_DisablesTheScenesOthers()
    {
        var day = InScene("Day", true);
        var night = InScene("Night", false);
        var space = InScene("Space", true);

        night.IsEnabled = true;

        Assert.Multiple(() =>
        {
            Assert.That(night.IsEnabled, Is.True);
            Assert.That(day.IsEnabled, Is.False);
            Assert.That(space.IsEnabled, Is.False);
        });
    }

    [Test]
    public void ASkyboxDisabled_LeavesTheOthersAsTheyAre()
    {
        var day = InScene("Day", true);
        var night = InScene("Night", false);

        day.IsEnabled = false;

        Assert.Multiple(() =>
        {
            Assert.That(day.IsEnabled, Is.False);
            Assert.That(night.IsEnabled, Is.False, "none is turned on in its place");
        });
    }

    // One on an entity out of the scene - built, not yet put in - is no business of the scene's.
    [Test]
    public void ASkyboxEnabledOutOfTheScene_LeavesTheScenesOneOn()
    {
        var day = InScene("Day", true);
        var apart = new Skybox { IsEnabled = false };
        new Entity(null, "Apart").AddComponent(apart);

        apart.IsEnabled = true;

        Assert.That(day.IsEnabled, Is.True);
    }

    private Skybox InScene(string name, bool isEnabled)
    {
        var skybox = new Skybox { IsEnabled = isEnabled };
        var entity = new Entity(null, name);
        entity.AddComponent(skybox);
        _world.EntityManager.AddEntity(entity);
        _world.ForceUpdate();
        _universe.Settle();
        return skybox;
    }
}
