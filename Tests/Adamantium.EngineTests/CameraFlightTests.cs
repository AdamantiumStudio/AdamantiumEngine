using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A camera's jump to an object: from however far, its distance to the object shrinks by the same share each
/// moment, so the object grows all the way there rather than appearing at the end.</summary>
[TestFixture]
public class CameraFlightTests
{
    private const int FlightMilliseconds = 1000;
    private const double FrameSeconds = 1.0 / 50;

    [Test]
    public void AJump_HalfwayThere_IsAsManyTimesNearerAsItStillHasToGo()
    {
        var camera = new CameraTemplate().BuildEntity(null, "Camera", WorldPosition.Zero, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f).GetComponent<Camera>();
        var body = new Entity(null, "Body");
        var target = new WorldPosition(3e8, 0, 1e9);
        body.Transform.Position = target;
        body.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 100.0) });
        var start = (camera.Owner.Transform.Position - target).Length();

        camera.JumpToObject(body, FlightMilliseconds);
        for (var i = 0; i < FlightMilliseconds / 2 / 1000.0 / FrameSeconds; i++)
        {
            camera.Update(new AppTime { FrameTime = FrameSeconds });
        }

        var halfway = (camera.Owner.Transform.Position - target).Length();
        for (var i = 0; i < FlightMilliseconds / 1000.0 / FrameSeconds; i++)
        {
            camera.Update(new AppTime { FrameTime = FrameSeconds });
        }

        var end = (camera.Owner.Transform.Position - target).Length();
        var ahead = Vector3<double>.Dot(target - camera.Owner.Transform.Position, camera.Forward);
        Assert.Multiple(() =>
        {
            // The view's direction is in floats.
            Assert.That(halfway, Is.EqualTo(Math.Sqrt(start * end)).Within(1e-4).Percent);
            Assert.That(end, Is.EqualTo(camera.FocusDistance).Within(1e-4).Percent, "it stops where it frames the body");
            Assert.That(ahead, Is.EqualTo(end).Within(1e-4).Percent, "with the body straight ahead");
        });
    }

    // What stands on ground settles as finer ground comes in under it, while the camera is on its way.
    [Test]
    public void ABodyThatMovesDuringAJump_IsStraightAheadAtItsEnd()
    {
        var camera = NewCamera();
        var body = NewBody(new WorldPosition(30, 0, 20));
        camera.JumpToObject(body, FlightMilliseconds);
        Frames(camera, FlightMilliseconds / 2);

        body.Transform.Position += new Vector3<double>(4, -3, 2);
        Frames(camera, FlightMilliseconds);

        Assert.That(AheadOf(camera, body), Is.EqualTo(camera.FocusDistance).Within(1e-4).Percent);
    }

    // Coarse ground stands over the place flown to; the finer ground that comes in a moment later does not.
    [Test]
    public void GroundThatLiftedAJumpsEnd_OnceLower_LetsTheCameraDownToTheBody()
    {
        var camera = NewCamera();
        var body = NewBody(new WorldPosition(30, 0, 20));
        // Up is minus Y: the ground five meters over where the camera flies to.
        camera.Ground = new WorldPosition(0, -5, 0);
        camera.JumpToObject(body, FlightMilliseconds);
        Frames(camera, FlightMilliseconds + 100);
        var lifted = camera.WorldPosition.Y;

        camera.Ground = new WorldPosition(0, 5, 0);
        Frames(camera, 100);

        Assert.Multiple(() =>
        {
            Assert.That(lifted, Is.EqualTo(-5).Within(1e-6), "the ground lifts it at first");
            Assert.That(AheadOf(camera, body), Is.EqualTo(camera.FocusDistance).Within(1e-4).Percent);
        });
    }

    [Test]
    public void ACameraMovedAfterItsJumpWasLifted_StaysWhereItWasMoved()
    {
        var camera = NewCamera();
        var body = NewBody(new WorldPosition(30, 0, 20));
        camera.Ground = new WorldPosition(0, -5, 0);
        camera.JumpToObject(body, FlightMilliseconds);
        Frames(camera, FlightMilliseconds + 100);

        camera.Owner.Transform.Position += new Vector3<double>(1, 0, 0);
        var moved = camera.Owner.Transform.Position;
        camera.Ground = new WorldPosition(0, 5, 0);
        Frames(camera, 100);

        Assert.That(camera.Owner.Transform.Position, Is.EqualTo(moved));
    }

    private static Camera NewCamera() =>
        new CameraTemplate().BuildEntity(null, "Camera", new WorldPosition(0, 0, -10), Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, float.PositiveInfinity).GetComponent<Camera>();

    private static Entity NewBody(WorldPosition at)
    {
        var body = new Entity(null, "Body");
        body.Transform.Position = at;
        body.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 1.0, 1.0, 1.0) });
        return body;
    }

    private static double AheadOf(Camera camera, Entity body) =>
        Vector3<double>.Dot(body.Transform.Position - camera.WorldPosition, camera.Forward);

    // The orientation cube after a jump: round the middle of the body, however big - it turned about a point that many
    // degrees of the field of view times the body's size ahead, and threw the camera off a planet for good.
    [TestCase(1.0)]
    [TestCase(1_000_000.0)]
    public void TurnedByTheOrientationCubeAfterAJump_TheBodyStaysInTheMiddleOfTheView(double size)
    {
        var camera = new CameraTemplate().BuildEntity(null, "Camera", new WorldPosition(0, 0, -size * 10),
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, float.PositiveInfinity).GetComponent<Camera>();
        var body = new Entity(null, "Body");
        var target = new WorldPosition(size * 3, 0, size * 2);
        body.Transform.Position = target;
        body.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, size, size, size) });
        camera.JumpToObject(body, FlightMilliseconds);
        Frames(camera, FlightMilliseconds + 100);
        var away = (camera.WorldPosition - target).Length();

        camera.RotateAroundSelectedObject(Quaternion.CreateFromYawPitchRoll<float>(1.2f, 0.4f, 0), 200);
        Frames(camera, 400);

        var toBody = target - camera.WorldPosition;
        Assert.Multiple(() =>
        {
            Assert.That(toBody.Length(), Is.EqualTo(away).Within(1e-3).Percent);
            Assert.That(Vector3<double>.Dot(toBody / toBody.Length(), camera.Forward), Is.GreaterThan(0.99999));
        });
    }

    // The cube clicked and the jump asked for one right after the other, either first: the camera ends before the body.
    [TestCase(true)]
    [TestCase(false)]
    public void AJumpAndATurnTogether_EndLookingAtTheBodyTheWayTheTurnSays(bool turnFirst)
    {
        var (camera, target) = CameraAndCube();
        var turned = Quaternion.CreateFromYawPitchRoll<float>(1.2f, 0.4f, 0);

        if (turnFirst)
        {
            camera.RotateAroundSelectedObject(turned, 500);
            Frames(camera, 60);
            camera.JumpToObject(body, 400);
        }
        else
        {
            camera.JumpToObject(body, 400);
            Frames(camera, 200);
            camera.RotateAroundSelectedObject(turned, 500);
        }

        Frames(camera, 1000);

        var toBody = target - camera.WorldPosition;
        Assert.Multiple(() =>
        {
            Assert.That(toBody.Length(), Is.EqualTo(camera.FocusDistance).Within(1e-3).Percent);
            Assert.That(Vector3<double>.Dot(toBody / toBody.Length(), camera.Forward), Is.GreaterThan(0.99999));
            Assert.That(Math.Abs(QuaternionF.Dot(camera.Rotation, turned)), Is.GreaterThan(0.9999f));
        });
    }

    // Sent elsewhere since the jump, the camera turns where it stands, not about a point as far ahead as the body was.
    [Test]
    public void TurnedByTheOrientationCubeElsewhere_TheCameraStaysWhereItIs()
    {
        var (camera, _) = CameraAndCube();
        camera.JumpToObject(body, 400);
        Frames(camera, 600);
        var elsewhere = camera.WorldPosition + camera.Forward * -500 + camera.Right * 2000;
        camera.MoveTo(elsewhere, 100);
        Frames(camera, 200);

        camera.RotateAroundSelectedObject(Quaternion.CreateFromYawPitchRoll<float>(1.2f, 0.4f, 0), 200);
        Frames(camera, 400);

        Assert.That((camera.WorldPosition - elsewhere).Length(), Is.LessThan(1e-3));
    }

    // A storm on a planet's far side: looked at the way the camera looks, the planet would be in between.
    [TestCase(1, 1)]
    [TestCase(-1, -1)]
    public void AJump_ToWhatStandsOnABody_EndsOverIt(double side, double looksAlong)
    {
        const double radius = 1_000_000;
        var camera = new CameraTemplate().BuildEntity(null, "Camera", new WorldPosition(0, 0, -radius * 5),
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, float.PositiveInfinity).GetComponent<Camera>();
        var planet = new Entity(null, "Planet");
        planet.AddComponent(new Ball { Radius = radius });
        var storm = new Entity(planet, "Storm");
        storm.Transform.Position = new WorldPosition(0, 0, -radius * side);
        storm.AddComponent(new Ball { Radius = radius / 4 });
        var target = storm.Transform.WorldPosition;

        camera.JumpToObject(storm, FlightMilliseconds);
        Frames(camera, FlightMilliseconds + 100);

        var stands = camera.WorldPosition;
        Assert.Multiple(() =>
        {
            Assert.That(stands.Z * side, Is.LessThan(-radius), "out of the planet, on the storm's side");
            Assert.That(camera.Forward.Z, Is.EqualTo(looksAlong).Within(1e-4));
            Assert.That(Vector3<double>.Dot(target - stands, camera.Forward), Is.EqualTo(camera.FocusDistance).Within(1e-3).Percent);
        });
    }

    [Test]
    public void AJumpToldToWait_StandsUntilToldNoMore()
    {
        var (camera, target) = CameraAndCube();
        camera.JumpToObject(body, 400);
        Frames(camera, 200);
        var stopped = camera.WorldPosition;
        for (var frame = 0; frame < 20; frame++)
        {
            camera.TellPace(0);
            Frames(camera, 1);
        }

        var waited = camera.WorldPosition;
        Frames(camera, 600);
        Assert.Multiple(() =>
        {
            Assert.That((waited - stopped).Length(), Is.LessThan(1e-9));
            Assert.That(camera.WorldPosition, Is.EqualTo(camera.Destination));
            Assert.That((camera.WorldPosition - target).Length(), Is.EqualTo(camera.FocusDistance).Within(1e-3).Percent);
        });
    }

    [Test]
    public void AJumpToldToWaitForever_StillArrives()
    {
        var (camera, target) = CameraAndCube();
        camera.JumpToObject(body, 400);
        for (var passed = 0.0; passed < 5; passed += FrameSeconds)
        {
            camera.TellPace(0);
            Frames(camera, 1);
        }

        Assert.That((camera.WorldPosition - target).Length(), Is.EqualTo(camera.FocusDistance).Within(1e-3).Percent);
    }

    private Entity body;

    private (Camera Camera, WorldPosition Target) CameraAndCube()
    {
        var camera = new CameraTemplate().BuildEntity(null, "Camera", new WorldPosition(0, 0, -1000),
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, float.PositiveInfinity).GetComponent<Camera>();
        body = new Entity(null, "Body");
        var target = new WorldPosition(300, 0, 200);
        body.Transform.Position = target;
        body.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 100.0) });
        return (camera, target);
    }

    private sealed class Ball : Component, IHasBounds
    {
        public double Radius { get; init; }

        public Bounds Bounds => new(Vector3<double>.Zero, new Vector3<double>(Radius), Quaternion<double>.Identity);
    }

    private static void Frames(Camera camera, double milliseconds)
    {
        for (var passed = 0.0; passed < milliseconds; passed += FrameSeconds * 1000)
            camera.Update(new AppTime { FrameTime = FrameSeconds });
    }
}
