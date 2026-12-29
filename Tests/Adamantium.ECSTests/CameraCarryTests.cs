using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary><see cref="Camera.Carry"/>: what a camera stands by is seen through it just as before, wherever that went.</summary>
[TestFixture]
public class CameraCarryTests
{
    private static readonly WorldPosition From = new(100, -50, 30);
    private static readonly WorldPosition To = new(-7000, 900, 12000);
    private static readonly Quaternion<double> Turn =
        Quaternion.CreateFromAxisAngle<double>(Vector3<double>.Normalize(new Vector3<double>(0.3, -1, 0.5)), 1.1);
    private static readonly Vector3<double> Thing = new(4, 2, -3);

    [Test]
    public void AThingCarriedWithTheCamera_IsSeenWhereItWas()
    {
        var camera = NewCamera();
        camera.RotateRelativeXY(20, 35);
        Frames(camera, 20);
        var before = Seen(camera, From + Thing);

        camera.Carry(From, To, Turn);
        Frames(camera, 20);

        AssertNear(Seen(camera, To + Vector3<double>.Transform(Thing, Turn)), before, 1e-4);
    }

    [Test]
    public void AFlightUnderWay_EndsAtThePlaceCarried()
    {
        var camera = NewCamera();
        var goal = new Vector3<double>(1, -2, 6);
        camera.MoveTo(From + goal, 500);
        Frames(camera, 200);
        camera.Carry(From, To, Turn);
        Frames(camera, 600);

        AssertNear(camera.WorldPosition - To, Vector3<double>.Transform(goal, Turn), 1e-6);
    }

    // Turned by hand after it, the camera keeps level by the up carried along with it.
    [Test]
    public void TheZenith_TurnsWithTheCamera()
    {
        var camera = NewCamera();
        camera.Zenith = -Vector3F.UnitY;
        Frames(camera, 20);

        camera.Carry(From, To, Turn);

        var up = Vector3<double>.Transform(-Vector3<double>.UnitY, Turn);
        AssertNear(camera.Zenith!.Value.As<double>(), up, 1e-6);
        camera.RotateRelativeXY(15, 40);
        Frames(camera, 20);
        var view = Matrix4x4.CreateFromQuaternion<float>(camera.Rotation);
        Assert.That(Vector3<double>.Dot(new Vector3<double>(view.M11, view.M21, view.M31), up), Is.EqualTo(0).Within(1e-5));
    }

    [Test]
    public void ACameraHungOnAnEntity_IsLeftToIt()
    {
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        var entity = new Entity(new Entity(null, "Host"), "Camera");
        entity.AddComponent(camera);
        var before = camera.Owner.Transform.Position;

        camera.Carry(From, To, Turn);

        Assert.That(camera.Owner.Transform.Position, Is.EqualTo(before));
    }

    // A car on a planet that flies and turns: the camera locked behind it is as steady as behind one on ground at rest.
    [Test]
    public void ACameraLockedBehindACarriedCar_IsAsSteadyAsOnGroundAtRest()
    {
        var atRest = ShakesOverTheGround(Vector3<double>.Zero, 0);
        var carried = ShakesOverTheGround(new Vector3<double>(2e6, 3e5, -1e5), 0.02);

        TestContext.Out.WriteLine($"the camera goes {atRest:F4} m over ground at rest, "
                                  + $"{carried:F4} m over ground that flies");
        Assert.That(carried, Is.EqualTo(atRest).Within(atRest * 0.1));
    }

    // How far the camera goes over the ground, frame to frame, while the car bounces 5 cm at 2 Hz on it.
    private static double ShakesOverTheGround(Vector3<double> way, double turned)
    {
        var axis = Vector3<double>.Normalize(new Vector3<double>(0.2, 1, 0.1));
        var spin = Quaternion.CreateFromAxisAngle(axis, turned);
        var middle = From;
        var stands = Quaternion<double>.Identity;
        var car = new Entity(null, "Car");
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        new Entity(car, "Camera").AddComponent(camera);
        var gone = 0.0;
        Vector3<double>? last = null;
        for (var frame = 0; frame < 180; frame++)
        {
            var before = middle;
            middle += way;
            stands = Quaternion<double>.Normalize(spin * stands);
            var bounce = 0.05 * Math.Sin(2 * Math.PI * 2 * frame / 60.0);
            car.Transform.Position = middle + Vector3<double>.Transform(new Vector3<double>(0, -100 + bounce, 0),
                stands);
            car.Transform.Rotation = stands;
            camera.Zenith = Vector3<double>.Transform(-Vector3<double>.UnitY, stands).As<float>();
            if (frame == 0)
                camera.SetThirdPersonCamera(car, new Vector3F(-10, 0, 0), CameraType.ThirdPersonLocked,
                    distanceToObject: 7);
            else
                camera.Carry(before, middle, spin);

            camera.Update(new AppTime { FrameTime = 1.0 / 60 });
            var place = Vector3<double>.Transform(camera.WorldPosition - middle, Quaternion<double>.Conjugate(stands));
            if (frame >= 60 && last is { } from)
                gone += (place - from).Length();

            last = place;
        }

        return gone;
    }

    private static Vector3<double> Seen(Camera camera, WorldPosition point) =>
        Vector3<double>.TransformNormal(point - camera.WorldPosition,
            Matrix4x4.CreateFromQuaternion<float>(camera.Rotation).As<double>());

    private static void AssertNear(Vector3<double> actual, Vector3<double> expected, double within) =>
        Assert.That((actual - expected).Length(), Is.LessThan(within), $"{actual} for {expected}");

    private static void Frames(Camera camera, double milliseconds)
    {
        for (var elapsed = 0.0; elapsed < milliseconds; elapsed += 1000.0 / 60)
            camera.Update(new AppTime { FrameTime = 1.0 / 60 });
    }

    private static Camera NewCamera()
    {
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        var entity = new Entity(null, "Camera");
        entity.AddComponent(camera);
        entity.Transform.Position = From + new Vector3<double>(0, 0, -10);
        camera.Update(new AppTime());
        return camera;
    }
}
