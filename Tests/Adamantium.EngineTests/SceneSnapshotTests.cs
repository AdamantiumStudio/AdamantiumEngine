using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A scene's state taken and put back - what Play in the editor does: what changed since goes back, the same
/// objects; what joined goes, unless retained; only what changed is put back.</summary>
[TestFixture]
public class SceneSnapshotTests
{
    private TestUniverse _universe;
    private EntityWorld _world;
    private Scene _scene;
    private Entity _group;
    private Entity _body;
    private Entity _lamp;

    [SetUp]
    public async Task MakeScene()
    {
        _universe = new TestUniverse();
        _universe.Satellites.Add<IUniverse>(_universe);
        _world = _universe.EntityWorld;
        SceneCode.Replace(_world, [], [typeof(SceneSnapshotTests).Assembly]);
        _scene = _world.MainScene;
        var file = new SceneFile();
        file.Markers.Add(new SceneMarker { Uid = 1, Name = "Group",
            Kind = SceneMarkerKind.Group, Position = new WorldPosition(1, 0, 0) });
        file.Markers.Add(new SceneMarker { Uid = 2, Name = "Body", Parent = 1, Position = new WorldPosition(0, 2, 0) });
        file.Lights.Add(new SceneLight { Uid = 3, Name = "Lamp", Type = LightType.Point, Intensity = 3, Range = 10 });
        var pushed = new SceneComponent { On = 2, Type = typeof(Pushed).FullName };
        pushed.Values.Add(new SceneValue(nameof(Pushed.Speed), "2"));
        file.Components.Add(pushed);
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
        _group = Named("Group");
        _body = Named("Body");
        _lamp = Named("Lamp");
    }

    [Test]
    public void WhatChanged_GoesBack()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        _group.Transform.Position = new WorldPosition(9, 9, 9);
        _body.GetComponent<Pushed>().Speed = 7;
        _lamp.GetComponent<Light>().Intensity = 0.5f;
        _body.IsEnabled = false;
        _world.EntityManager.SetOwner(_body, null);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_group.Transform.Position, Is.EqualTo(new WorldPosition(1, 0, 0)));
            Assert.That(_body.GetComponent<Pushed>().Speed, Is.EqualTo(2));
            Assert.That(_lamp.GetComponent<Light>().Intensity, Is.EqualTo(3));
            Assert.That(_body.IsEnabled, Is.True);
            Assert.That(_body.Owner, Is.SameAs(_group));
            Assert.That(_body.Transform.Position, Is.EqualTo(new WorldPosition(0, 2, 0)));
        });
    }

    // A game drives the car away and turns the camera behind it: put back, the camera has the very place, turn and
    // distance it had, none worked out again of the others - else a scene played and stopped counts as changed.
    [Test]
    public async Task ACameraBehindACar_GoesBackToTheLastDigit()
    {
        var file = new SceneFile();
        file.Markers.Add(new SceneMarker
        {
            Uid = 10, Name = "Car", Kind = SceneMarkerKind.Group,
            Position = new WorldPosition(965.8901459620208, -2.1077222051211217, 470.0923804532589),
            Rotation = new Quaternion<double>(-0.0008277751676267385, 0.7253744053894925,
                -0.003320518437274089, 0.6883460328580528)
        });
        file.Cameras.Add(new SceneCamera
        {
            Uid = 11, Name = "Chase", Parent = 10, Type = CameraType.ThirdPersonLocked, Distance = 134.11729431152344,
            Rotation = new Quaternion<double>(-0.07420619577169418, 0.28639471530914307,
                0.022254271432757378, 0.9549745321273804)
        });
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
        var car = Named("Car");
        var camera = Named("Chase").GetComponent<Camera>();
        Drive(camera, 5);
        var was = Saved(car);

        var snapshot = SceneSnapshot.Take(_scene);
        car.Transform.Position = new WorldPosition(900, -1, 400);
        car.Transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3<double>.UnitY, 0.7);
        camera.RotateRelativeXY(20, 5);
        Drive(camera, 60);
        snapshot.Restore();
        _world.ForceUpdate();
        Drive(camera, 60);

        Assert.That(Saved(car), Is.EqualTo(was));
    }

    private static void Drive(Camera camera, int frames)
    {
        for (var frame = 0; frame < frames; frame++)
            camera.Update(new AppTime { FrameTime = 0.004 + frame % 7 * 0.003 });
    }

    private static (WorldPosition Place, Quaternion<double> Turn, double Distance) Saved(Entity car)
    {
        var camera = SceneCapture.Capture([car]).Cameras.Single();
        return (camera.Position, camera.Rotation, camera.Distance);
    }

    // A component of the engine's saved by type goes back as a game's does: the one the scene had gets its values, the
    // one a game added goes.
    [Test]
    public void AnInspectorComponentOfTheEngine_GoesBack_AndOneAddedInAGameGoes()
    {
        var beacon = new Beacon { Range = 2 };
        _body.AddComponent(beacon);
        _world.ForceUpdate();
        var snapshot = SceneSnapshot.Take(_scene);
        beacon.Range = 9;
        _group.AddComponent(new Beacon());
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_body.GetComponent<Beacon>(), Is.SameAs(beacon));
            Assert.That(beacon.Range, Is.EqualTo(2));
            Assert.That(_group.ContainsComponent<Beacon>(), Is.False);
        });
    }

    // A hinge and a fixed joint from the scene, the hinge held to the post: built so, written back so, and put back as
    // they were after a game changed the hinge - the same component - and gave the gate and the post joints of their own.
    [Test]
    public async Task Joints_AreBuilt_Written_AndPutBack()
    {
        var file = new SceneFile();
        file.Markers.Add(new SceneMarker { Uid = 20, Name = "Post" });
        var gateEntry = new SceneMarker
        {
            Uid = 21, Name = "Gate", Position = new WorldPosition(1, 0, 0),
            Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Dynamic },
            Joints =
            [
                new SceneJoint
                {
                    Kind = Adamantium.DarkMatter.JointKind.Hinge, Connected = 20, Anchor = new Vector3F(-1, 0, 0)
                },
                new SceneJoint { Kind = Adamantium.DarkMatter.JointKind.Fixed }
            ]
        };
        file.Markers.Add(gateEntry);
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
        var gate = Named("Gate");
        var post = Named("Post");
        var hinge = gate.GetComponent<HingeJoint>();
        var written = SceneCapture.Capture(_scene).Markers.Find(entry => entry.Name == "Gate")?.Joints;

        var snapshot = SceneSnapshot.Take(_scene);
        hinge.Anchor = new Vector3F(5, 5, 5);
        post.AddComponent(new BallJoint());
        gate.AddComponent(new SliderJoint());
        _world.ForceUpdate();
        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(hinge?.ConnectedBody, Is.SameAs(post));
            Assert.That(written, Has.Count.EqualTo(2));
            Assert.That(written?.Find(joint => joint.Kind == Adamantium.DarkMatter.JointKind.Hinge)?.Connected,
                Is.EqualTo((System.UInt128)20));
            Assert.That(gate.GetComponent<HingeJoint>(), Is.SameAs(hinge), "the same component");
            Assert.That(gate.GetComponent<FixedJoint>(), Is.Not.Null);
            Assert.That(gate.GetComponent<SliderJoint>(), Is.Null, "the game's joint on the gate taken off");
            Assert.That(hinge?.Anchor, Is.EqualTo(new Vector3F(-1, 0, 0)));
            Assert.That(post.GetComponent<Joint>(), Is.Null, "the game's joint taken off");
        });
    }

    // What a game did, held: the scene stays as it left it; put before, it is as it was - what joined gone, what was
    // taken out back; put after again, as the game left it.
    [Test]
    public void ChangesRecorded_PutBeforeAndAfter()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        _group.Transform.Position = new WorldPosition(9, 9, 9);
        _body.GetComponent<Pushed>().Speed = 7;
        _lamp.GetComponent<Light>().Intensity = 0.5f;
        var made = new Entity(null, "Made");
        _world.EntityManager.AddEntity(made, _scene);
        _world.EntityManager.RemoveEntity(_lamp);
        _world.ForceUpdate();

        var changes = snapshot.KeepChanges();
        _world.ForceUpdate();
        var stillAsLeft = InScene(made) && !InScene(_lamp) && _group.Transform.Position == new WorldPosition(9, 9, 9);

        changes.PutBefore();
        _world.ForceUpdate();
        var groupBefore = _group.Transform.Position;
        var speedBefore = _body.GetComponent<Pushed>().Speed;
        var madeBefore = InScene(made);
        var lampBefore = InScene(_lamp);
        var intensityBefore = _lamp.GetComponent<Light>().Intensity;

        changes.PutAfter();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(stillAsLeft, Is.True, "still as the game left it");
            Assert.That(groupBefore, Is.EqualTo(new WorldPosition(1, 0, 0)));
            Assert.That(speedBefore, Is.EqualTo(2));
            Assert.That(madeBefore, Is.False, "what joined, gone");
            Assert.That(lampBefore, Is.True, "what was taken out, back");
            Assert.That(intensityBefore, Is.EqualTo(3));
            Assert.That(_group.Transform.Position, Is.EqualTo(new WorldPosition(9, 9, 9)), "after: as the game left it");
            Assert.That(_body.GetComponent<Pushed>().Speed, Is.EqualTo(7));
            Assert.That(InScene(made), Is.True, "what joined, back");
            Assert.That(InScene(_lamp), Is.False, "what was taken out, out again");
        });
    }

    // The scene's time went on while a game played it: it goes back with the rest.
    [Test]
    public void TheScenesTime_GoesBack()
    {
        _scene.Environment.Time = 5;
        _scene.Environment.TimeSpeed = 10;
        var snapshot = SceneSnapshot.Take(_scene);
        _scene.Environment.Time = 9;
        _scene.Environment.TimeSpeed = 60;

        snapshot.Restore();

        Assert.That((_scene.Environment.Time, _scene.Environment.TimeSpeed), Is.EqualTo((5d, 10d)));
    }

    // Recorded, the time alone is a change, put before and after as the entities are.
    [Test]
    public void TheScenesTimeRecorded_IsPutBeforeAndAfter()
    {
        var nothing = SceneSnapshot.Take(_scene).KeepChanges().HasChanges;
        var snapshot = SceneSnapshot.Take(_scene);
        _scene.Environment.Time = 9;

        var changes = snapshot.KeepChanges();
        changes.PutBefore();
        var before = _scene.Environment.Time;
        changes.PutAfter();

        Assert.Multiple(() =>
        {
            Assert.That(nothing, Is.False);
            Assert.That(changes.HasChanges, Is.True);
            Assert.That(before, Is.Zero);
            Assert.That(_scene.Environment.Time, Is.EqualTo(9));
        });
    }

    private bool InScene(Entity entity) =>
        entity.Scene == _scene && !_world.EntityManager.IsBeingRemoved(entity) && _world.EntityManager.GetSiblingIndex(entity) >= 0;

    // A game's physics changes put back: a body given during the game goes, one changed is as it was, a shape's collider
    // swapped is its template's again.
    [Test]
    public async Task BodiesAndCollidersChangedInAGame_GoBack()
    {
        var file = new SceneFile();
        file.Shapes.Add(new SceneShape
        {
            Uid = 10, Name = "Crate", Type = typeof(CubeShape).FullName,
            Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Dynamic, Mass = 2 }
        });
        file.Shapes.Add(new SceneShape { Uid = 11, Name = "Plain", Type = typeof(CubeShape).FullName });
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
        var crate = Named("Crate");
        var plain = Named("Plain");
        var snapshot = SceneSnapshot.Take(_scene);
        var crateBody = crate.GetComponent<RigidBody>();
        crateBody.Mass = 9;
        plain.AddComponent(new RigidBody());
        Adamantium.ECS.Physics.PhysicsParts.SetCollider(plain, ColliderKind.Sphere);
        _group.AddComponent(new RigidBody());
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(crate.GetComponent<RigidBody>()?.Mass, Is.EqualTo(2));
            Assert.That(crate.GetComponent<RigidBody>(), Is.SameAs(crateBody), "the body it had, so it keeps its speed");
            Assert.That(plain.GetComponent<RigidBody>(), Is.Null);
            Assert.That(plain.GetComponent<Collider>(), Is.TypeOf<BoxCollider>(), "the template's again");
            Assert.That(_group.GetComponent<RigidBody>(), Is.Null);
        });
    }

    // A layer renamed while a game's changes are held: put back either way, the bodies and colliders name the new one -
    // those changed, and one taken out that comes back.
    [Test]
    public async Task ChangesRecorded_ThroughALayerRenamed_NameTheNewLayer()
    {
        var file = new SceneFile();
        file.Shapes.Add(new SceneShape
        {
            Uid = 10, Name = "Crate", Type = typeof(CubeShape).FullName,
            Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Dynamic, Layer = "Ghosts" },
            Collider = new SceneCollider { Kind = ColliderKind.Box, Traits = new ColliderTraits { Layer = "Ghosts" } }
        });
        file.Shapes.Add(new SceneShape
        {
            Uid = 11, Name = "Lost", Type = typeof(CubeShape).FullName,
            Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Dynamic, Layer = "Ghosts" }
        });
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
        var crate = Named("Crate");
        var lost = Named("Lost");
        var snapshot = SceneSnapshot.Take(_scene);
        crate.GetComponent<RigidBody>().Mass = 9;
        _world.EntityManager.RemoveEntity(lost);
        _world.ForceUpdate();
        var changes = snapshot.KeepChanges();
        _world.ForceUpdate();
        var namedBefore = changes.NamesLayer("Ghosts");

        // The scene shown is renamed by its editor; what is recorded, here.
        crate.GetComponent<RigidBody>().Layer = "Spirits";
        crate.GetComponent<Collider>().Layer = "Spirits";
        changes.RenameLayer("Ghosts", "Spirits");
        changes.PutBefore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(namedBefore, Is.True);
            Assert.That(changes.NamesLayer("Ghosts"), Is.False);
            Assert.That(changes.NamesLayer("Spirits"), Is.True);
            Assert.That(crate.GetComponent<RigidBody>().Mass, Is.Not.EqualTo(9), "put back");
            Assert.That(crate.GetComponent<RigidBody>().Layer, Is.EqualTo("Spirits"));
            Assert.That(crate.GetComponent<Collider>().Layer, Is.EqualTo("Spirits"));
            Assert.That(InScene(lost), Is.True, "what was taken out, back");
            Assert.That(lost.GetComponent<RigidBody>().Layer, Is.EqualTo("Spirits"));
        });
    }

    // A collider sized and moved in a game is the template's fitted one again; one the scene sizes keeps its sizes.
    [Test]
    public async Task AColliderSizedInAGame_GoesBack()
    {
        var file = new SceneFile();
        file.Shapes.Add(new SceneShape { Uid = 11, Name = "Plain", Type = typeof(CubeShape).FullName });
        var sized = new ColliderShapeEdits { IsFitted = false, Size = new Vector3F(3), Position = new Vector3F(0, -1, 0) };
        file.Shapes.Add(new SceneShape
        {
            Uid = 12, Name = "Sized", Type = typeof(CubeShape).FullName,
            Collider = new SceneCollider { Kind = ColliderKind.Box, Shape = sized }
        });
        await new SceneBuilder(_scene, new CountingAssets()).Build(file);
        _world.ForceUpdate();
        var plain = Named("Plain").GetComponent<BoxCollider>();
        var sizedBox = Named("Sized").GetComponent<BoxCollider>();
        var snapshot = SceneSnapshot.Take(_scene);
        plain.Size = new Vector3F(5);
        plain.Position = new Vector3F(1, 0, 0);
        sizedBox.Size = new Vector3F(7);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            var back = Named("Plain").GetComponent<BoxCollider>();
            Assert.That(back.IsFitted, Is.True);
            Assert.That(back.Size, Is.EqualTo(new Vector3F(1)));
            Assert.That(back.Position.Length(), Is.LessThan(1e-6f));
            Assert.That(Named("Sized").GetComponent<BoxCollider>().GetShape(), Is.EqualTo(sized));
            Assert.That(back, Is.SameAs(plain), "the same collider, sized as the template's");
        });
    }

    [Test]
    public void WhatJoined_Goes_AndWhatWasTakenOut_ComesBack_TheSameObject()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        var spawned = new Entity(null, "Spawned");
        _world.EntityManager.AddEntity(spawned, _scene);
        var child = new Entity(_group, "Child");
        _world.EntityManager.RemoveEntity(_lamp);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_scene.RootEntities, Does.Not.Contain(spawned));
            Assert.That(_group.Dependencies, Does.Not.Contain(child));
            Assert.That(_scene.RootEntities, Does.Contain(_lamp));
            Assert.That(_lamp.GetComponent<Light>().Intensity, Is.EqualTo(3));
        });
    }

    // A part taken out - not a root - comes back under its owner, in the world again.
    [Test]
    public void APartTakenOut_ComesBackUnderItsOwner()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        _world.EntityManager.RemoveEntity(_body);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_body.Owner, Is.SameAs(_group));
            Assert.That(_group.Dependencies, Does.Contain(_body));
            Assert.That(_world.EntityManager.IsBeingRemoved(_body), Is.False);
            Assert.That(_body.Scene, Is.SameAs(_scene));
        });
    }

    // Hung under an entity of no scene, an entity leaves the scene: it comes back too.
    [Test]
    public void AnEntityHungOutsideTheScene_ComesBack()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        _world.EntityManager.SetOwner(_lamp, new Entity(null, "Nowhere"));
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_lamp.Scene, Is.SameAs(_scene));
            Assert.That(_scene.RootEntities, Does.Contain(_lamp));
        });
    }

    [Test]
    public void ANameAndAPlaceAmongTheRoots_GoBack()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        var order = _scene.RootEntities.ToList();
        _group.Name = "Renamed";
        _world.EntityManager.PlaceAt(_lamp, 0);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_group.Name, Is.EqualTo("Group"));
            Assert.That(_scene.RootEntities, Is.EqualTo(order));
        });
    }

    [Test]
    public void AnEntityRetained_Stays_WithWhatStandsInIt()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        var spawned = new Entity(null, "Spawned");
        _world.EntityManager.AddEntity(spawned, _scene);
        _world.ForceUpdate();
        var part = new Entity(spawned, "Part");

        snapshot.Restore(new HashSet<Entity> { spawned });
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_scene.RootEntities, Does.Contain(spawned));
            Assert.That(spawned.Dependencies, Does.Contain(part));
        });
    }

    // The cost of putting back follows the changes: only what changed is recorded.
    [Test]
    public void OnlyWhatChanged_IsRecorded()
    {
        SceneSnapshot.Take(_scene);

        _group.Transform.Position = new WorldPosition(5, 0, 0);

        Assert.Multiple(() =>
        {
            Assert.That(_scene.Changes.Changed, Is.EquivalentTo(new[] { _group }));
            Assert.That(_scene.Changes.Added, Is.Empty);
            Assert.That(_scene.Changes.Removed, Is.Empty);
        });
    }

    // Not values but structure: a game component taken off, an entity moved among its siblings - both go back.
    [Test]
    public void AComponentTakenOff_AndAPlaceAmongSiblings_GoBack()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        var order = _scene.RootEntities.ToList();
        _body.RemoveComponent(_body.GetComponent<Pushed>());
        _world.EntityManager.PlaceAt(_lamp, 0);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_body.GetComponent<Pushed>()?.Speed, Is.EqualTo(2));
            Assert.That(_scene.RootEntities, Is.EqualTo(order));
        });
    }

    // Two of an entity's children moved, one past the other: all its children stand as they stood.
    [Test]
    public void ChildrenMovedAround_StandAsTheyStood()
    {
        var first = new Entity(_group, "First");
        var second = new Entity(_group, "Second");
        _world.ForceUpdate();
        var order = _group.Dependencies.ToList();
        var snapshot = SceneSnapshot.Take(_scene);
        _world.EntityManager.PlaceAt(second, 0);
        _world.ForceUpdate();
        _world.EntityManager.PlaceAt(_body, 2);
        _world.ForceUpdate();

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.That(_group.Dependencies, Is.EqualTo(order));
    }

    // Taken out, then changed while out, an entity comes back with its state as it was.
    [Test]
    public void AnEntityChangedWhileOut_ComesBackAsItWas()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        _world.EntityManager.RemoveEntity(_lamp);
        _world.ForceUpdate();
        _lamp.Visible = false;
        _lamp.Transform.Position = new WorldPosition(7, 7, 7);

        snapshot.Restore();
        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_lamp.Visible, Is.True);
            Assert.That(_lamp.Transform.Position, Is.EqualTo(new WorldPosition(0, 0, 0)));
        });
    }

    // Drawn again, an entity has not changed; one that joined is among those joined, not changed.
    [Test]
    public void ARedraw_IsNotAChange()
    {
        SceneSnapshot.Take(_scene);
        var spawned = new Entity(null, "Spawned");

        _lamp.NotifyUpdated();
        _world.EntityManager.AddEntity(spawned, _scene);

        Assert.Multiple(() =>
        {
            Assert.That(_scene.Changes.Changed, Is.Empty);
            Assert.That(_scene.Changes.Added, Is.EquivalentTo(new[] { spawned }));
        });
    }

    [Test]
    public void AfterRestoring_NothingIsRecorded()
    {
        var snapshot = SceneSnapshot.Take(_scene);
        _group.Transform.Position = new WorldPosition(5, 0, 0);

        snapshot.Restore();
        _group.Transform.Position = new WorldPosition(6, 0, 0);

        Assert.Multiple(() =>
        {
            Assert.That(_scene.Changes.IsRecording, Is.False);
            Assert.That(_scene.Changes.Changed, Is.Empty);
        });
    }

    // What is generated is its maker's - a terrain's pieces - which goes on making, showing and taking them out by
    // itself: put back, or recorded and put before and after, a scene touches none of it.
    [TestCase(false)]
    [TestCase(true)]
    public void WhatIsGenerated_StaysAsItsMakerLeftIt(bool keepsChanges)
    {
        var shownLater = new Entity(_group, "Shown later") { IsTransient = true, Visible = false };
        var takenOut = new Entity(_group, "Taken out") { IsTransient = true };
        var under = new Entity(takenOut, "Under it");
        _world.ForceUpdate();
        var snapshot = SceneSnapshot.Take(_scene);
        shownLater.Visible = true;
        _world.EntityManager.RemoveEntity(takenOut);
        var made = new Entity(_group, "Made") { IsTransient = true };
        var heldByMade = new Entity(made, "Held by it");
        _group.Transform.Position = new WorldPosition(9, 9, 9);
        _world.ForceUpdate();

        if (keepsChanges)
        {
            var changes = snapshot.KeepChanges();
            changes.PutBefore();
            _world.ForceUpdate();
            changes.PutAfter();
            _world.ForceUpdate();
            changes.PutBefore();
        }
        else
        {
            snapshot.Restore();
        }

        _world.ForceUpdate();

        Assert.Multiple(() =>
        {
            Assert.That(_group.Transform.Position, Is.EqualTo(new WorldPosition(1, 0, 0)), "the scene's own goes back");
            Assert.That(shownLater.Visible, Is.True);
            Assert.That(InScene(made), Is.True, "made since, still there");
            Assert.That(InScene(heldByMade), Is.True);
            Assert.That(InScene(takenOut), Is.False, "taken out since, still gone");
            Assert.That(InScene(under), Is.False);
        });
    }

    private Entity Named(string name)
    {
        var stack = new Stack<Entity>(_scene.RootEntities);
        while (stack.Count > 0)
        {
            var entity = stack.Pop();
            if (entity.Name == name)
                return entity;

            foreach (var part in entity.Dependencies)
            {
                stack.Push(part);
            }
        }

        Assert.Fail($"No {name} in the scene");
        return null;
    }
}
