using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>Settings a component has as objects of their own: a change in them is the component's, a scene keeps them
/// whole, and what is put back leaves the same objects where nothing changed.</summary>
[TestFixture]
public class ComponentSettingsTests
{
    private TestUniverse _universe;
    private EntityWorld _world;
    private Scene _scene;

    [SetUp]
    public void SetUp()
    {
        _universe = new TestUniverse();
        _universe.Satellites.Add<IUniverse>(_universe);
        _world = _universe.EntityWorld;
        SceneCode.Replace(_world, [], [typeof(ComponentSettingsTests).Assembly]);
        _scene = _world.MainScene;
    }

    [Test]
    public void AChange_HoweverDeep_CountsAsTheEntitys()
    {
        var ship = new Ship();
        var entity = new Entity(null, "Ship");
        entity.AddComponent(ship);
        var tank = new NozzleSettings();

        AssertCounts(entity, () => ship.Engine.Thrust = 5, "a value");
        AssertCounts(entity, () => ship.Engine.Nozzle.Width = 5, "a part's value");
        AssertCounts(entity, () => ship.Engine.Tanks.Add(tank), "an item added");
        AssertCounts(entity, () => tank.Width = 5, "an item's value");
        AssertCounts(entity, () => ship.Engine.Tanks.Remove(tank), "an item removed");
        AssertCounts(entity, () => ship.Engine = new EngineSettings(), "other settings");

        var count = entity.ChangeCount;
        tank.Width = 7;
        Assert.That(entity.ChangeCount, Is.EqualTo(count), "an item taken away is the component's no more");
    }

    [Test]
    public void ACopy_HoldsTheSame_AndChangesApart()
    {
        var settings = Sample();

        var copy = settings.Copy();
        settings.Nozzle.Width = 100;
        settings.Tanks[0].Width = 100;

        Assert.Multiple(() =>
        {
            Assert.That(copy.Thrust, Is.EqualTo(7));
            Assert.That(copy.Nozzle.Width, Is.EqualTo(3));
            Assert.That(copy.Tanks.Select(tank => tank.Width), Is.EqualTo(new[] { 4.0, 5.0 }));
        });
    }

    [Test]
    public void ValuesTakenOn_LeaveThePartsTheObjectsTheyAre()
    {
        var settings = Sample();
        var (nozzle, first) = (settings.Nozzle, settings.Tanks[0]);
        var other = new EngineSettings { Thrust = 9 };
        other.Nozzle.Width = 8;
        other.Tanks.Add(new NozzleSettings { Width = 6 });

        settings.CopyFrom(other);

        Assert.Multiple(() =>
        {
            Assert.That(settings.Thrust, Is.EqualTo(9));
            Assert.That(settings.Nozzle, Is.SameAs(nozzle));
            Assert.That(nozzle.Width, Is.EqualTo(8));
            Assert.That(settings.Tanks, Is.EqualTo(new[] { first }));
            Assert.That(first.Width, Is.EqualTo(6));
        });

        settings.CopyFrom(Sample());
        Assert.That(settings.Tanks.Select(tank => tank.Width), Is.EqualTo(new[] { 4.0, 5.0 }));
    }

    [Test]
    public void AnEntityCopied_HasSettingsOfItsOwn()
    {
        var entity = new Entity(null, "Ship");
        entity.AddComponent(new Ship { Engine = Sample() });

        var engine = entity.Duplicate().GetComponent<Ship>().Engine;

        Assert.That(engine, Is.Not.SameAs(entity.GetComponent<Ship>().Engine));
        Assert.That(engine.Tanks, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task AScene_WritesThemWhole_AndReadsThemBack()
    {
        await Build();
        ShipOfScene().Engine = Sample();

        var file = WriteAndRead();
        var entry = file.Components.Single();
        var other = new TestUniverse();
        other.Satellites.Add<IUniverse>(other);
        SceneCode.Replace(other.EntityWorld, [], [typeof(ComponentSettingsTests).Assembly]);
        await new SceneBuilder(other.EntityWorld.MainScene, new CountingAssets()).Build(file);
        other.EntityWorld.ForceUpdate();
        var ship = other.EntityWorld.MainScene.RootEntities.Single().GetComponent<Ship>();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Values.Count(value => value.IsXml), Is.EqualTo(1));
            Assert.That(ship.Mass, Is.EqualTo(1));
            Assert.That(ship.Engine.Thrust, Is.EqualTo(7));
            Assert.That(ship.Engine.Nozzle.Width, Is.EqualTo(3));
            Assert.That(ship.Engine.Tanks.Select(tank => tank.Width), Is.EqualTo(new[] { 4.0, 5.0 }));
        });
    }

    [Test]
    public async Task ASnapshotPutBack_LeavesSettingsTheSameObjects()
    {
        await Build();
        var ship = ShipOfScene();
        var engine = ship.Engine;

        var snapshot = SceneSnapshot.Take(_scene);
        ship.Mass = 50;
        snapshot.Restore();
        _world.ForceUpdate();
        Assert.That(ship.Mass, Is.EqualTo(1));
        Assert.That(ship.Engine, Is.SameAs(engine));

        engine.Tanks.Add(new NozzleSettings { Width = 4 });
        var tanks = engine.Tanks;
        var tank = tanks[0];
        snapshot = SceneSnapshot.Take(_scene);
        engine.Nozzle.Width = 50;
        tank.Width = 50;
        tanks.Add(new NozzleSettings());
        snapshot.Restore();
        _world.ForceUpdate();
        Assert.Multiple(() =>
        {
            Assert.That(ship.Engine, Is.SameAs(engine), "an inspector's lines are of it");
            Assert.That(engine.Nozzle.Width, Is.EqualTo(1));
            Assert.That(engine.Tanks, Is.SameAs(tanks).And.Count.EqualTo(1));
            Assert.That(tanks[0], Is.SameAs(tank));
            Assert.That(tank.Width, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task SettingsNoSceneCanWrite_AreLeftOut_TheRestIsWritten()
    {
        await Build();
        _scene.RootEntities.Single().AddComponent(new Barge { Mass = 3 });

        var barge = WriteAndRead().Components.Single(entry => entry.Type == typeof(Barge).FullName);

        Assert.That(barge.Values.Select(value => value.Name), Does.Contain(nameof(Barge.Mass)));
        Assert.That(barge.Values.Select(value => value.Name), Does.Not.Contain(nameof(Barge.Cargo)));
    }

    private static EngineSettings Sample()
    {
        var settings = new EngineSettings { Thrust = 7 };
        settings.Nozzle.Width = 3;
        settings.Tanks.Add(new NozzleSettings { Width = 4 });
        settings.Tanks.Add(new NozzleSettings { Width = 5 });
        return settings;
    }

    private async Task Build()
    {
        var file = new SceneFile();
        file.Markers.Add(new SceneMarker { Uid = 1, Name = "Ship" });
        file.Components.Add(new SceneComponent { On = 1, Type = typeof(Ship).FullName });
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
    }

    private Ship ShipOfScene() => _scene.RootEntities.Single().GetComponent<Ship>();

    private SceneFile WriteAndRead()
    {
        using var stream = new MemoryStream();
        SceneCapture.Capture(_scene).Write(stream);
        TestContext.Out.WriteLine(Encoding.UTF8.GetString(stream.ToArray()));
        stream.Position = 0;
        return SceneFile.Read(stream);
    }

    private static void AssertCounts(Entity entity, TestDelegate change, string what)
    {
        var count = entity.ChangeCount;
        change();
        Assert.That(entity.ChangeCount, Is.GreaterThan(count), what);
    }
}
