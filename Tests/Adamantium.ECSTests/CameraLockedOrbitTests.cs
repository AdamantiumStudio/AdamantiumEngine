using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A camera locked behind what it follows, turned by hand: round it level as well as up and down, and, while a
/// game plays its scene, back behind it once let go.</summary>
[TestFixture]
public class CameraLockedOrbitTests
{
    private static (Scene Scene, Entity Subject, Camera Camera) Behind()
    {
        var world = new EntityWorld(new Adamantium.Core.DependencyInjection.AdamantiumDependencyContainer(), new Satellites());
        var subject = new Entity(null, "Car");
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        new Entity(subject, "Camera").AddComponent(camera);
        world.EntityManager.AddEntity(subject);
        camera.Update(new AppTime());
        camera.SetThirdPersonCamera(subject, new Vector3F(-10, 0, 0), CameraType.ThirdPersonLocked, distanceToObject: 8);
        camera.Update(new AppTime());
        return (world.MainScene, subject, camera);
    }

    // Far from the world's origin - on a planet round its sun - the ground under it is told from where it stands, a
    // little differently each frame, no finer than places are told apart there; lifted onto it, it stands still.
    [Test]
    public void LiftedOntoGroundToldAlmostTheSameEachFrame_FarFromTheWorldsOrigin_ItStandsStill()
    {
        var (_, subject, camera) = Behind();
        subject.Transform.Position = new WorldPosition(6.9e9, 2e6, 1.7e9);
        camera.Update(new AppTime());
        var ground = camera.Owner.Transform.WorldPosition.Y - 1;
        var places = new HashSet<WorldPosition>();
        for (var frame = 0; frame < 24; frame++)
        {
            var at = camera.Owner.Transform.WorldPosition;
            camera.TellGround(new WorldPosition(at.X, ground + (frame % 3 - 1) * 2e-6, at.Z));
            camera.Update(new AppTime { FrameTime = 0.016 });
            if (frame >= 3)
                places.Add(camera.Owner.Transform.Position);
        }

        Assert.That(places, Has.Count.EqualTo(1), "places it stood at");
    }

    // Frames of any length behind a car that stands turned and leaning, far round it: nothing moved, so neither does
    // the camera - else a scene no one touched counts as changed.
    [TestCase(20)]
    [TestCase(134.11729431152344)]
    [TestCase(900)]
    public void BehindACarThatStands_ItStandsStill_HoweverLongTheFrames(double radius)
    {
        var (_, subject, camera) = BehindAParkedCar(radius);
        CatchUpAfterADrive(subject, camera);
        var places = new HashSet<WorldPosition>();
        for (var frame = 0; frame < 600; frame++)
        {
            camera.Update(new AppTime { FrameTime = 0.004 + frame % 7 * 0.003 });
            places.Add(camera.Owner.Transform.Position);
        }

        Assert.That(places, Has.Count.EqualTo(1), "places it stood at");
    }

    // Made again of what a scene's file keeps of it - its place, its turn and its distance - it stands exactly where
    // the file says.
    [TestCase(20)]
    [TestCase(134.11729431152344)]
    [TestCase(900)]
    public void MadeAgainOfWhatWasSaved_ItStandsWhereItWasSaved(double radius)
    {
        var (_, subject, camera) = BehindAParkedCar(radius);
        CatchUpAfterADrive(subject, camera);
        var saved = camera.Owner.Transform.Position;
        var (_, _, again) = BehindAParkedCar(radius);
        again.Rotation = camera.Rotation;
        again.Owner.Transform.Position = saved;
        again.Update(new AppTime { FrameTime = 0.016 });

        Assert.That(again.Owner.Transform.Position, Is.EqualTo(saved));
    }

    // Round something as large as a planet a couple of meters are a move still, not the rounding of a large orbit.
    [Test]
    public void DrawnBackAFewMetersInAHugeOrbit_ItMoves()
    {
        var (_, _, camera) = BehindAParkedCar(6.4e6);
        camera.Update(new AppTime { FrameTime = 0.016 });
        var stood = camera.Owner.Transform.Position;
        camera.Radius += 2;
        camera.Update(new AppTime { FrameTime = 0.016 });

        Assert.That((camera.Owner.Transform.Position - stood).Length(), Is.EqualTo(2).Within(1));
    }

    // The car comes round and back to where it was parked, and the camera follows it there.
    private static void CatchUpAfterADrive(Entity subject, Camera camera)
    {
        var parked = subject.Transform.Rotation;
        subject.Transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3<double>.UnitY, 0.4) * parked;
        for (var frame = 0; frame < 60; frame++)
            camera.Update(new AppTime { FrameTime = 0.016 });

        subject.Transform.Rotation = parked;
        for (var frame = 0; frame < 900; frame++)
            camera.Update(new AppTime { FrameTime = 0.004 + frame % 7 * 0.003 });
    }

    // As a truck left in a field by a drive: turned some way, leaning a little, a kilometer from the world's origin;
    // the camera turned round it by hand and drawn back. Not updated yet: its place is still to be given.
    private static (Scene Scene, Entity Subject, Camera Camera) BehindAParkedCar(double radius)
    {
        var world = new EntityWorld(new Adamantium.Core.DependencyInjection.AdamantiumDependencyContainer(),
            new Satellites());
        var subject = new Entity(null, "Car");
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        new Entity(subject, "Camera").AddComponent(camera);
        world.EntityManager.AddEntity(subject);
        subject.Transform.Position = new WorldPosition(965.8901459620208, -2.1077222051211217, 470.0923804532589);
        subject.Transform.Rotation = new Quaternion<double>(-0.0008277751676267385, 0.7253744053894925,
            -0.003320518437274089, 0.6883460328580528);
        camera.Type = CameraType.ThirdPersonLocked;
        camera.Radius = radius;
        camera.LookPoint = null;
        camera.Rotation = QuaternionF.Conjugate(new QuaternionF(-0.0742062f, 0.2863947f, 0.0222543f, 0.9549745f));
        return (world.MainScene, subject, camera);
    }

    // Told the ground stands over where it orbits, it is lifted straight up onto the ground, still looking at the car;
    // told none, it orbits where it would.
    [TestCase(true, 1)]
    [TestCase(false, 1)]
    [TestCase(true, 2)]
    [TestCase(false, 2)]
    public void ToldTheGroundOverIt_ItIsLiftedOntoIt_StillLookingAtWhatItFollows(bool isTold, double scale)
    {
        var (_, subject, camera) = Behind();
        subject.Transform.BaseScale = new Vector3F((float)scale);
        camera.Update(new AppTime());
        var free = camera.Owner.Transform.WorldPosition;
        // Up is minus Y: the ground a meter over the camera; it is held its clearance over that.
        var ground = new WorldPosition(0, free.Y - 1, 0);
        for (var frame = 0; frame < 3; frame++)
        {
            if (isTold)
                camera.TellGround(ground);

            camera.Update(new AppTime { FrameTime = 0.016 });
        }

        var at = camera.Owner.Transform.WorldPosition;
        var toSubject = Vector3<double>.Normalize(subject.Transform.WorldPosition - at);
        Assert.Multiple(() =>
        {
            Assert.That(at.Y, Is.EqualTo(isTold ? ground.Y - Camera.GroundClearance : free.Y).Within(1e-3),
                isTold ? "over the ground" : "as it was");
            Assert.That(at.X, Is.EqualTo(free.X).Within(1e-3), "straight up");
            Assert.That(Vector3<double>.Dot(camera.Forward, toSubject), Is.GreaterThan(0.999), "looking at it");
        });
    }

    // Turned by the orientation cube - a face clicked, or the cube dragged as it turns -, it stays on the car: it goes
    // on with it, where the cube turned it. Set free, it was left behind as the car drove off.
    [Test, Combinatorial]
    public void TurnedByTheOrientationCube_ItGoesOnWithWhatItFollows(
        [Values("ThirdPersonLocked", "ThirdPersonFree", "ThirdPersonFreeAlt")] string type, [Values] bool isDragged,
        [Values] bool isPlayed)
    {
        var (scene, subject, camera) = Behind();
        if (isPlayed)
            GameRun.Start(scene);
        camera.SetThirdPersonCamera(subject, Vector3F.Zero, CameraType.Parse(type), distanceToObject: 8);
        camera.Update(new AppTime());
        var turned = Quaternion.CreateLookToLH<float>(Vector3F.Normalize(new Vector3F(-1, 0.3f, 0.2f)), Vector3F.UnitY);

        camera.RotateAroundSelectedObject(turned, 200);
        camera.Update(new AppTime { FrameTime = 0.1 });
        if (isDragged)
            camera.CancelTravel();

        for (var frame = 0; frame < 20; frame++)
        {
            subject.Transform.Position += new Vector3<double>(0, 0, -1);
            camera.Update(new AppTime { FrameTime = 0.016 });
        }

        var fromSubject = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        Assert.Multiple(() =>
        {
            Assert.That(camera.Type, Is.EqualTo(CameraType.Parse(type)), "still following");
            Assert.That(fromSubject.Length(), Is.EqualTo(8).Within(1e-2), "as far from it");
            Assert.That(Vector3<double>.Dot(camera.Forward, Vector3<double>.Normalize(-fromSubject)),
                Is.GreaterThan(0.999), "looking at it");
            if (!isDragged)
                Assert.That(Math.Abs(QuaternionF.Dot(camera.Rotation, turned)), Is.GreaterThan(0.9999f), "as turned");
        });
    }

    // The cube's top looks straight down: locked behind its subject, it stops at its orbit's steepest, the horizon
    // level.
    [Test]
    public void TurnedToLookStraightDown_ItStopsAtItsSteepest([Values(1, -1)] int way)
    {
        var (_, subject, camera) = Behind();

        camera.RotateAroundSelectedObject(
            Quaternion.CreateLookToLH<float>(new Vector3F(0, way, 0), Vector3F.ForwardLH), 200);
        for (var frame = 0; frame < 20; frame++)
            camera.Update(new AppTime { FrameTime = 0.016 });

        var dip = double.RadiansToDegrees(Math.Asin(camera.Forward.Y));
        Assert.Multiple(() =>
        {
            Assert.That(dip, Is.EqualTo(way * Camera.MaxOrbitSteepness).Within(0.1));
            Assert.That(camera.Right.Y, Is.EqualTo(0).Within(1e-3), "no roll");
            Assert.That(camera.Subject, Is.SameAs(subject));
        });
    }

    // Turned by the cube in a game, it swings back behind its subject when told to, as after a turn by hand.
    [Test]
    public void TurnedByTheOrientationCubeInAGame_ItReturnsBehindWhenTold()
    {
        var (scene, _, camera) = Behind();
        GameRun.Start(scene);
        camera.ReturnsOnItsOwn = false;
        var behind = camera.Rotation;
        camera.RotateAroundSelectedObject(Quaternion.CreateFromYawPitchRoll<float>(1.2f, 0.3f, 0), 200);
        for (var frame = 0; frame < 20; frame++)
            camera.Update(new AppTime { FrameTime = 0.016 });

        camera.ReturnBehind();
        for (var frame = 0; frame < 600; frame++)
            camera.Update(new AppTime { FrameTime = 0.016 });

        Assert.That(Math.Abs(QuaternionF.Dot(camera.Rotation, behind)), Is.GreaterThan(0.9999f));
    }

    // Turned a quarter round level, by a drag or a stick, it stands as far from the car and as high, a quarter round
    // from where it was.
    [TestCase(false)]
    [TestCase(true)]
    public void TurnedLevel_ItGoesRoundWhatItFollows_AsHighAsItWas(bool byStick)
    {
        var (_, subject, camera) = Behind();
        var before = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;

        if (byStick)
            camera.RotateUp(90);
        else
            camera.RotateRelativeXY(0, 90);
        camera.Update(new AppTime());
        var after = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;

        var toSubject = Vector3<double>.Normalize(-after);
        Assert.Multiple(() =>
        {
            Assert.That(after.Length(), Is.EqualTo(before.Length()).Within(1e-3), "as far");
            Assert.That(after.Y, Is.EqualTo(before.Y).Within(1e-3), "as high");
            Assert.That(before.X * after.X + before.Z * after.Z, Is.EqualTo(0).Within(1e-2), "a quarter round");
            Assert.That(Vector3<double>.Dot(camera.Forward, toSubject), Is.GreaterThan(0.999), "looking at it");
        });
    }

    // Its subject leaning - on a slope, on its side, on its roof or its tail -, the camera behind it keeps the horizon
    // level, whichever way round it was turned, and stands as high over it.
    [Test, Combinatorial]
    public void ItsSubjectLeaning_TheHorizonStaysLevel([Values(0, 20, 90)] double pitch, [Values(0, 25, 180)] double roll,
        [Values(0, 70)] float round)
    {
        var (_, subject, camera) = Behind();
        camera.RotateRelativeXY(0, round);
        camera.Update(new AppTime());
        var height = camera.Owner.Transform.WorldPosition.Y - subject.Transform.WorldPosition.Y;

        subject.Transform.Rotation = Quaternion.CreateFromYawPitchRoll<double>(double.DegreesToRadians(40),
            double.DegreesToRadians(pitch), double.DegreesToRadians(roll));
        for (var frame = 0; frame < 300; frame++)
            camera.Update(new AppTime { FrameTime = 1.0 / 60 });

        Assert.Multiple(() =>
        {
            Assert.That(camera.Right.Y, Is.EqualTo(0).Within(1e-3), "no roll");
            // A view's Up is its second axis, down the screen.
            Assert.That(camera.Up.Y, Is.GreaterThan(0), "the right way up");
            Assert.That(camera.Owner.Transform.WorldPosition.Y - subject.Transform.WorldPosition.Y,
                Is.EqualTo(height).Within(1e-2), "as high");
        });
    }

    // Moved to another side by hand, a few steps on as the move tool drags it, a camera looking down on its subject stays
    // level, still looking at it.
    [TestCase(true)]
    [TestCase(false)]
    public void MovedToAnotherSide_ItStaysLevel(bool isLocked)
    {
        var type = isLocked ? CameraType.ThirdPersonLocked : CameraType.ThirdPersonFree;
        var (_, subject, camera) = Behind();
        camera.SetThirdPersonCamera(subject, Vector3F.Zero, type, distanceToObject: 8);
        camera.Rotation = Quaternion.CreateLookToLH<float>(Vector3F.Normalize(new Vector3F(0.6f, 0.35f, 0.7f)), Vector3F.UnitY);
        camera.Update(new AppTime());
        Assume.That(camera.Right.Y, Is.EqualTo(0).Within(1e-4), "level to begin with");
        for (var step = 0; step < 20; step++)
        {
            camera.Owner.Transform.Position += new Vector3<double>(-0.7, 0.05, 0);
            camera.Update(new AppTime());
        }

        var toSubject = Vector3<double>.Normalize(subject.Transform.WorldPosition - camera.Owner.Transform.WorldPosition);
        Assert.Multiple(() =>
        {
            Assert.That(camera.Right.Y, Is.EqualTo(0).Within(1e-3), "no roll");
            Assert.That(camera.Up.Y, Is.GreaterThan(0), "the right way up");
            Assert.That(Vector3<double>.Dot(camera.Forward, toSubject), Is.GreaterThan(0.999), "looking at it");
        });
    }

    // Saved with a roll, it stands level again, where it stood.
    [Test]
    public void SavedWithARoll_ItStandsLevel_WhereItStood()
    {
        var (_, _, camera) = Behind();
        var before = camera.Owner.Transform.WorldPosition;
        camera.Rotation = QuaternionF.Multiply(
            Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitZ, float.DegreesToRadians(6)), camera.Rotation);
        camera.Update(new AppTime());

        Assert.Multiple(() =>
        {
            Assert.That(camera.Right.Y, Is.EqualTo(0).Within(1e-3), "no roll");
            Assert.That((camera.Owner.Transform.WorldPosition - before).Length(), Is.EqualTo(0).Within(1e-3), "where it stood");
        });
    }

    // Let go while its scene plays, it swings back behind once its subject has gone along a while; with its subject
    // standing it stays where it was turned, as it does in the editor.
    [TestCase(true, true, ExpectedResult = true)]
    [TestCase(true, false, ExpectedResult = false)]
    [TestCase(false, true, ExpectedResult = false)]
    public bool LetGo_ItSwingsBackBehind_OnlyAsItsSubjectGoesInAGame(bool plays, bool goes)
    {
        var (scene, subject, camera) = Behind();
        var run = plays ? GameRun.Start(scene) : null;
        var behind = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        camera.RotateRelativeXY(0, 90);
        camera.Update(new AppTime { FrameTime = 0.016 });

        for (var frame = 0; frame < 300; frame++)
        {
            if (goes)
                subject.Transform.Position += new Vector3<double>(0, 0, 5 * 0.016);

            camera.Update(new AppTime { FrameTime = 0.016 });
        }

        var now = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        run?.Stop();
        return (now - behind).Length() < 0.05;
    }

    // Not swinging back on its own, it stays turned to the side as long as it is left; told to, it swings back behind.
    [Test]
    public void NotReturningOnItsOwn_ItStaysTurned_UntilToldBack()
    {
        var (scene, subject, camera) = Behind();
        camera.ReturnsOnItsOwn = false;
        var run = GameRun.Start(scene);
        var behind = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        camera.RotateRelativeXY(0, 90);
        for (var frame = 0; frame < 300; frame++)
            camera.Update(new AppTime { FrameTime = 0.016 });

        var left = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        camera.ReturnBehind();
        for (var frame = 0; frame < 300; frame++)
            camera.Update(new AppTime { FrameTime = 0.016 });

        var told = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        run.Stop();
        Assert.Multiple(() =>
        {
            Assert.That((left - behind).Length(), Is.GreaterThan(5), "left turned");
            Assert.That((told - behind).Length(), Is.LessThan(0.05), "back behind");
        });
    }

    // Held turned - turned again each frame - it does not swing back meanwhile.
    [Test]
    public void HeldTurned_ItDoesNotSwingBack()
    {
        var (scene, subject, camera) = Behind();
        var run = GameRun.Start(scene);
        var behind = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        for (var frame = 0; frame < 200; frame++)
        {
            camera.RotateRelativeXY(0, frame == 0 ? 90 : 0.001f);
            camera.Update(new AppTime { FrameTime = 0.016 });
        }

        var now = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        run.Stop();
        Assert.That((now - behind).Length(), Is.GreaterThan(5));
    }

    // Pitched as far as it goes either way, by a drag or a stick, it stops short of looking straight down or up.
    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(false, true)]
    public void PitchedFar_ItStopsShortOfStraightDownOrUp(bool down, bool byStick)
    {
        var (_, subject, camera) = Behind();
        for (var step = 0; step < 30; step++)
        {
            if (byStick)
                camera.RotateRight(down ? 10 : -10);
            else
                camera.RotateRelativeXY(down ? 10 : -10, 0);
            camera.Update(new AppTime());
        }

        var offset = camera.Owner.Transform.WorldPosition - subject.Transform.WorldPosition;
        var steepness = double.RadiansToDegrees(Math.Asin(Math.Abs(offset.Y) / offset.Length()));
        Assert.That(steepness, Is.EqualTo(Camera.MaxOrbitSteepness).Within(0.5));
    }
}
