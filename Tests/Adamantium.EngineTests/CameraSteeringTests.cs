using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Tools;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A camera of the scene that an output looks through, steered by the mouse: one edit from the press to the
/// release, told once the camera has been still a moment, that puts the camera back either way.</summary>
[TestFixture]
public class CameraSteeringTests
{
    private TestUniverse universe;
    private TestOutput output;
    private Camera camera;
    private InputService input;
    private TransformService transforms;

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));
        universe.Satellites.Add(new InputActions());
        output = new TestOutput();
        universe.Add(output);
        var cameraEntity = new CameraTemplate().BuildEntity(null, "Scene camera", WorldPosition.Zero,
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        camera = cameraEntity.GetComponent<Camera>();
        output.Camera = camera;
        universe.EntityWorld.EntityManager.AddEntity(cameraEntity);
        transforms = new TransformService(universe.EntityWorld);
        transforms.Initialize();
        input = new InputService(universe.EntityWorld);
        Frame();
    }

    [Test]
    public void APan_IsOneEdit_ToldWhenItIsOver()
    {
        List<EntityEdit> edits = [];
        input.CameraSteered += (_, e) => edits.Add(e.Edit);
        var start = camera.Owner.Transform.Position;
        output.Pointer = new Vector2F(400, 300);
        Frame();
        output.Button(MouseButton.Middle, InputType.Down);
        Frame();
        output.Pointer = new Vector2F(460, 320);
        Frame();
        output.Pointer = new Vector2F(520, 340);
        Frame();
        var toldWhilePanning = edits.Count;
        output.Button(MouseButton.Middle, InputType.Up);
        for (int i = 0; i < 30; i++)
        {
            Frame();
        }

        var moved = camera.Owner.Transform.Position;
        edits[0].ApplyBefore();
        var back = camera.Owner.Transform.Position;

        Assert.Multiple(() =>
        {
            Assert.That((moved - start).Length(), Is.GreaterThan(1e-6), "the pan moves the camera");
            Assert.That(toldWhilePanning, Is.Zero, "nothing while panning");
            Assert.That(edits, Has.Count.EqualTo(1), "one edit for the whole pan");
            Assert.That(back, Is.EqualTo(start));
        });
    }

    // A trackpad has no middle button: Shift with two fingers slides the camera as it would, along the screen and without
    // turning it - not the look the fingers give alone.
    [Test]
    public void ShiftAndTwoFingers_SlideTheCamera_AlongTheScreen()
    {
        var start = camera.Owner.Transform.Position;
        var turned = camera.Rotation;
        var right = camera.Right;
        output.Pointer = new Vector2F(400, 300);
        output.Key(Keys.LeftShift, InputType.Down);
        Frame();
        output.Gesture(new Vector2F(40, 0), 1, 0);
        Frame();
        output.Key(Keys.LeftShift, InputType.Up);
        Frame();

        var moved = camera.Owner.Transform.Position - start;
        Assert.Multiple(() =>
        {
            Assert.That(moved.Length(), Is.GreaterThan(1e-6), "the camera slides");
            Assert.That(Vector3<double>.Dot(moved, right) / moved.Length(), Is.EqualTo(-1).Within(1e-6),
                "to the left, as the fingers pull what is under them to the right");
            Assert.That(camera.Rotation, Is.EqualTo(turned), "without turning");
        });
    }

    // An isometric view switched on and taken back flows back as it flowed: only the switch is set back, not the turn the
    // camera is making on its own.
    [Test]
    public void AnIsometricViewTakenBack_SetsOnlyTheSwitch()
    {
        var entity = camera.Owner;
        var before = EditedState.Of(entity);
        camera.IsIsometric = true;
        var after = EditedState.Of(entity);
        var edit = new EntityEdit([new EditedEntity(entity, before, after)]);
        var turning = Quaternion.CreateFromAxisAngle<float>(new Vector3F(0, 1, 0), 0.3f);
        camera.Rotation = turning;

        edit.ApplyBefore();

        Assert.Multiple(() =>
        {
            Assert.That(camera.IsIsometric, Is.False);
            Assert.That(camera.Rotation, Is.EqualTo(turning), "the camera's own turn is left to it");
        });
    }

    // A turn of the wheel moves the camera over many frames - setting off gently, none of them most of the way - and as
    // far, all told, as at once; one edit in all.
    [Test]
    public void ATurnOfTheWheel_GlidesTheCamera()
    {
        List<EntityEdit> edits = [];
        input.CameraSteered += (_, e) => edits.Add(e.Edit);
        var start = camera.Owner.Transform.Position;
        var focus = camera.FocusDistance;
        output.Wheel(120, new Vector2F(400, 300));
        List<double> moves = [];
        var before = start;
        for (var i = 0; i < 60; i++)
        {
            Frame();
            moves.Add((camera.Owner.Transform.Position - before).Length());
            before = camera.Owner.Transform.Position;
        }

        var all = (before - start).Length();
        var most = moves.Max();
        Assert.Multiple(() =>
        {
            Assert.That(all, Is.EqualTo(focus * (1 - 1 / camera.ZoomStep)).Within(1e-6), "a notch in all");
            Assert.That(moves[0], Is.LessThan(most), "gently at first");
            Assert.That(most, Is.LessThan(all * 0.25));
            Assert.That(moves[^1], Is.Zero, "and it stops");
            Assert.That(edits, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ACameraWithNoZoomTime_ZoomsAtOnce()
    {
        camera.ZoomTime = 0;
        var start = camera.Owner.Transform.Position;
        var focus = camera.FocusDistance;
        output.Wheel(120, new Vector2F(400, 300));
        Frame();

        Assert.That((camera.Owner.Transform.Position - start).Length(),
            Is.EqualTo(focus * (1 - 1 / camera.ZoomStep)).Within(1e-6));
    }

    // Sent elsewhere mid-glide, the camera is carried no further than a share of what is under the pointer there.
    [Test]
    public void ACameraSentElsewhereMidGlide_StaysThere()
    {
        var wall = new Entity(null, "Wall");
        wall.Transform.Position = new WorldPosition(0, 0, 500);
        wall.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 1.0) });
        universe.EntityWorld.EntityManager.AddEntity(wall);
        Frame();
        output.Wheel(120, new Vector2F(400, 300));
        Frame();
        var there = new WorldPosition(1e9, 0, 0);
        camera.Owner.Transform.Position = there;
        for (var i = 0; i < 60; i++)
        {
            Frame();
        }

        Assert.That((camera.Owner.Transform.Position - there).Length(), Is.LessThan(camera.ZFar));
    }

    // With the pointer past the edge of what the view holds, the wheel zooms as far as with it on that.
    [Test]
    public void ThePointerBesideSomething_ZoomsAsOverIt()
    {
        var wall = new Entity(null, "Wall");
        wall.Transform.Position = new WorldPosition(0, 0, 500);
        wall.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 1.0) });
        universe.EntityWorld.EntityManager.AddEntity(wall);
        camera.ZoomTime = 0;
        camera.FocusDistance = 2;
        Frame();
        var start = camera.Owner.Transform.Position;
        output.Wheel(120, new Vector2F(790, 10));
        Frame();

        var ahead = Vector3<double>.Dot(camera.Owner.Transform.Position - start, camera.Forward);
        Assert.That(ahead, Is.EqualTo(499.5 * (1 - 1 / camera.ZoomStep)).Within(0.1));
    }

    // Standing on the ground with far hills in view, the sky over them is risen into by the camera's height.
    [Test]
    public void ThePointerBesideSomethingFar_ZoomsNoFartherThanTheNearestSurface()
    {
        var wall = new Entity(null, "Wall");
        wall.Transform.Position = new WorldPosition(0, 0, 500);
        wall.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 1.0) });
        universe.EntityWorld.EntityManager.AddEntity(wall);
        camera.ZoomTime = 0;
        FrameTelling(40);
        var start = camera.Owner.Transform.Position;
        output.Wheel(120, new Vector2F(790, 10));
        FrameTelling(40);

        var ahead = Vector3<double>.Dot(camera.Owner.Transform.Position - start, camera.Forward);
        Assert.That(ahead, Is.EqualTo(40 * (1 - 1 / camera.ZoomStep)).Within(0.01));
    }

    // In murky water a notch takes a share of the way to where the camera's sight ends, not to a wall far past it.
    [Test]
    public void ACameraThatSeesOnlySoFar_ZoomsByItsSight()
    {
        var wall = new Entity(null, "Wall");
        wall.Transform.Position = new WorldPosition(0, 0, 500);
        wall.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 1.0) });
        universe.EntityWorld.EntityManager.AddEntity(wall);
        camera.ZoomTime = 0;
        FrameTelling(double.PositiveInfinity, 20);
        var start = camera.Owner.Transform.Position;
        output.Wheel(120, new Vector2F(400, 300));
        FrameTelling(double.PositiveInfinity, 20);

        var ahead = Vector3<double>.Dot(camera.Owner.Transform.Position - start, camera.Forward);
        Assert.That(ahead, Is.EqualTo(20 * (1 - 1 / camera.ZoomStep)).Within(0.01));
    }

    // The nearest sight told of in a frame is the camera's the next; a frame that tells of none leaves it unbounded.
    [Test]
    public void TheNearestSightToldOf_IsTheCamerasForAFrame()
    {
        camera.TellSight(300);
        camera.TellSight(40);
        camera.TellSight(double.NaN);
        camera.Update(new AppTime());
        var told = camera.SightDistance;
        camera.Update(new AppTime());

        Assert.Multiple(() =>
        {
            Assert.That(told, Is.EqualTo(40));
            Assert.That(camera.SightDistance, Is.EqualTo(double.PositiveInfinity));
        });
    }

    [Test]
    public void ACameraGoneUnderTheWater_ZoomsByItsSightAtOnce_NotToTheFloor()
    {
        var floor = new Entity(null, "Floor");
        floor.Transform.Position = new WorldPosition(0, 0, 5000);
        floor.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 10000.0, 10000.0, 1.0) });
        universe.EntityWorld.EntityManager.AddEntity(floor);
        camera.ZoomTime = 0;
        // The water stands over z = 1, the camera looking down along z: told of it over the water, it is under it after.
        var level = new WorldPosition(0, 0, camera.WorldPosition.Z + 1);
        var up = new Vector3<double>(0, 0, -1);
        camera.TellSightUnder(level, up, 20);
        FrameTelling(double.PositiveInfinity);
        var over = camera.SightDistance;
        camera.TellSightUnder(level, up, 20);
        FrameTelling(double.PositiveInfinity);
        camera.Owner.Transform.Position += camera.Forward * 2;
        var start = camera.Owner.Transform.Position;
        output.Wheel(120, new Vector2F(400, 300));
        FrameTelling(double.PositiveInfinity);

        var ahead = Vector3<double>.Dot(camera.Owner.Transform.Position - start, camera.Forward);
        Assert.Multiple(() =>
        {
            Assert.That(over, Is.EqualTo(double.PositiveInfinity));
            Assert.That(ahead, Is.EqualTo(20 * (1 - 1 / camera.ZoomStep)).Within(0.01));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OfTwoWatersOneOverTheOther_TheOneTheCameraIsIn_BoundsItsSight(bool lowerFirst)
    {
        var up = -Vector3<double>.UnitY;
        var at = camera.WorldPosition;
        var tells = new List<Action>
        {
            () => camera.TellSightUnder(at + up * 5, up, 20),
            () => camera.TellSightUnder(at - up * 3, up, 10)
        };
        if (lowerFirst)
        {
            tells.Reverse();
        }

        tells.ForEach(tell => tell());
        camera.Update(new AppTime());

        Assert.That(camera.SightDistance, Is.EqualTo(20));
    }

    // A world that flies takes its camera and its water along: told of the water under it, the camera is over it there.
    [TestCase(false)]
    [TestCase(true)]
    public void ACameraCarriedWithTheWaterUnderIt_IsStillOverIt(bool carriedBeforeItUpdates)
    {
        var up = -Vector3<double>.UnitY;
        var from = camera.WorldPosition;
        camera.TellSightUnder(from - up * 500, up, 24);
        if (!carriedBeforeItUpdates)
        {
            camera.Update(new AppTime());
        }

        camera.Carry(from, from - up * 1000, Quaternion<double>.Identity);
        if (carriedBeforeItUpdates)
        {
            camera.Update(new AppTime());
        }

        Assert.That(camera.SightDistance, Is.EqualTo(double.PositiveInfinity));
    }

    [Test]
    public void TheMovementKeysUnderWater_GoNoFasterThanItsSightLets()
    {
        FrameTelling(1000, 20);
        var start = camera.Owner.Transform.Position;
        output.Key(Keys.W, InputType.Down);
        FrameTelling(1000, 20);
        output.Key(Keys.W, InputType.Up);

        Assert.That((camera.Owner.Transform.Position - start).Length(), Is.EqualTo(10.0 / 60).Within(1e-6));
    }

    // The nearest surface told of in a frame is the camera's the next; a frame that tells of none leaves it none.
    [Test]
    public void TheNearestSurfaceToldOf_IsTheCamerasForAFrame()
    {
        camera.TellSurface(300);
        camera.TellSurface(40);
        camera.TellSurface(double.NaN);
        camera.TellSurface(900);
        camera.Update(new AppTime());
        var told = camera.SurfaceDistance;
        camera.Update(new AppTime());

        Assert.Multiple(() =>
        {
            Assert.That(told, Is.EqualTo(40));
            Assert.That(camera.SurfaceDistance, Is.EqualTo(double.PositiveInfinity));
        });
    }

    // Far out in space with nothing under the pointer, a notch takes a share of the way to the nearest surface - not of
    // the way to where the camera last looked, a world away.
    [Test]
    public void TheWheelOverNothing_ReachesForTheNearestSurface()
    {
        camera.ZoomTime = 0;
        camera.FocusDistance = 1e9;
        FrameTelling(1000);
        var start = camera.Owner.Transform.Position;
        output.Wheel(120, new Vector2F(400, 300));
        FrameTelling(1000);

        Assert.That((camera.Owner.Transform.Position - start).Length(),
            Is.EqualTo(1000 * (1 - 1 / camera.ZoomStep)).Within(1e-6));
    }

    // The movement keys cross the way to the nearest surface in two seconds, however far it is; near it, they go at the
    // camera's own speed.
    [TestCase(1e9)]
    [TestCase(0.5)]
    public void TheMovementKeys_GoByTheNearestSurface(double surface)
    {
        FrameTelling(surface);
        var start = camera.Owner.Transform.Position;
        output.Key(Keys.W, InputType.Down);
        FrameTelling(surface);
        output.Key(Keys.W, InputType.Up);

        var speed = Math.Max(camera.Velocity, surface / 2);
        Assert.That((camera.Owner.Transform.Position - start).Length(), Is.EqualTo(speed / 60).Within(speed * 1e-9));
    }

    // An orbiting camera's keys are notches of its zoom, an ortho one's scale its view: however far the nearest surface,
    // they go by the camera's own speed - a surface's way would send them off past any number.
    [TestCase(false)]
    [TestCase(true)]
    public void TheMovementKeys_OfAnOrbitingOrOrthoCamera_GoByItsOwnSpeed(bool ortho)
    {
        if (ortho)
        {
            camera.ProjectionType = Adamantium.ECS.Components.CameraProjectionType.Ortho;
        }
        else
        {
            var subject = new Entity(null, "Subject");
            universe.EntityWorld.EntityManager.AddEntity(subject);
            Frame();
            camera.HostChangeTime = 0;
            universe.EntityWorld.EntityManager.SetOwner(camera.Owner, subject);
            camera.SetThirdPersonCamera(subject, Vector3F.Zero, CameraType.ThirdPersonFree, distanceToObject: 10);
        }

        Frame();
        FrameTelling(1e7);
        var start = camera.Owner.Transform.Position;
        output.Key(Keys.W, InputType.Down);
        FrameTelling(1e7);
        output.Key(Keys.W, InputType.Up);

        var moved = (camera.Owner.Transform.Position - start).Length();
        Assert.That(double.IsFinite(moved) && moved < camera.Velocity, Is.True, $"moved {moved} m in a frame, {camera.Type}");
    }

    private void FrameTelling(double surface, double sight = double.PositiveInfinity)
    {
        camera.TellSurface(surface);
        camera.TellSight(sight);
        Frame();
    }

    private void Frame()
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        output.Frame();
        // As a universe does each frame: the actions read off the output, which takes both the keyboard and the pointer.
        universe.Satellites.Get<InputActions>().Update(output.Input, output.Input);
        input.Update(new AppTime { FrameTime = 1.0 / 60 });
        transforms.Update(new AppTime { FrameTime = 1.0 / 60 });
    }
}
