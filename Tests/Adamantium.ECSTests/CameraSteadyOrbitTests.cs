using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

// A car rocks and bounces on its springs; the camera locked behind it follows its way, not its shaking.
[TestFixture]
public class CameraSteadyOrbitTests
{
    private const double Frame = 1.0 / 60;

    private static (Entity Car, Camera Camera) Hung(float steadiness)
    {
        var car = new Entity(null, "Car");
        car.Transform.Position = new WorldPosition(0, -0.6, -15);
        var camera = new Camera(60, 800, 600, 0.1f, 10000f) { Steadiness = steadiness };
        new Entity(car, "Camera").AddComponent(camera);
        camera.Update(new AppTime());
        camera.SetThirdPersonCamera(car, new Vector3F(-10, 0, 0), CameraType.ThirdPersonLocked, distanceToObject: 7);
        camera.Update(new AppTime());
        return (car, camera);
    }

    // How far the view and the camera swing about, frame to frame, while the car rocks 3° and bounces 5 cm at 2 Hz.
    private static (double Look, double Stand) Shaking(float steadiness)
    {
        var (car, camera) = Hung(steadiness);
        double look = 0, stand = 0;
        Vector3<double>? lastForward = null;
        WorldPosition? lastStanding = null;
        for (var frame = 0; frame < 180; frame++)
        {
            var time = frame * Frame;
            var rock = Math.Sin(2 * Math.PI * 2 * time);
            car.Transform.Rotation = Quaternion.CreateFromYawPitchRoll<double>(0, double.DegreesToRadians(3) * rock, double.DegreesToRadians(2) * rock);
            car.Transform.Position = new WorldPosition(0, -0.6 + 0.05 * rock, -15);
            camera.Update(new AppTime { FrameTime = Frame });
            if (frame >= 60 && lastForward is { } forward && lastStanding is { } standing)
            {
                look += (camera.Forward - forward).Length();
                stand += (camera.Owner.Transform.WorldPosition - standing).Length();
            }

            lastForward = camera.Forward;
            lastStanding = camera.Owner.Transform.WorldPosition;
        }

        return (look, stand);
    }

    [Test]
    public void ACarRockingOnItsSprings_HardlyShakesTheView()
    {
        var held = Shaking(0);
        var steadied = Shaking(0.35f);
        TestContext.Out.WriteLine($"held fast: look {held.Look:F4}, stand {held.Stand:F4}; steadied: look {steadied.Look:F4}, stand {steadied.Stand:F4}");
        // A level view does not turn at all then, but for the rounding of its numbers.
        Assert.That(steadied.Look, Is.LessThan(Math.Max(held.Look * 0.3, 1e-9)), "the view");
        Assert.That(steadied.Stand, Is.LessThan(held.Stand * 0.3), "where it stands");
    }

    [Test]
    public void ACarTurned_IsFollowedRound_UntilBehindItAgain()
    {
        var (car, camera) = Hung(0.35f);
        var behind = camera.Owner.Transform.Position;
        car.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.UnitY, double.Pi / 3);
        camera.Update(new AppTime { FrameTime = Frame });
        var swungAtOnce = (camera.Owner.Transform.Position - behind).Length();
        for (var frame = 0; frame < 150; frame++)
            camera.Update(new AppTime { FrameTime = Frame });

        Assert.That(swungAtOnce, Is.GreaterThan(1), "it lags behind a turn at first");
        Assert.That((camera.Owner.Transform.Position - behind).Length(), Is.LessThan(0.01), "and is behind it again");
    }

    [Test]
    public void ACarDriving_IsNotLeftBehind()
    {
        var (car, camera) = Hung(0.35f);
        var behind = camera.Owner.Transform.Position;
        for (var frame = 0; frame < 120; frame++)
        {
            car.Transform.Position = new WorldPosition(0, -0.6, -15 + 30 * frame * Frame);
            camera.Update(new AppTime { FrameTime = Frame });
        }

        Assert.That((camera.Owner.Transform.Position - behind).Length(), Is.LessThan(1e-3));
    }

    [TestCase(0)]
    [TestCase(12.3)]
    public void BehindACarThatStands_TheCameraChangesNothing(double turned)
    {
        var (car, camera) = Hung(0.35f);
        car.Transform.Position = new WorldPosition(8016.249126166, -14.139582536, 3683.628716561);
        car.Transform.Rotation = Quaternion.CreateFromYawPitchRoll<double>(turned, 0.05, 0.02);
        for (var frame = 0; frame < 600; frame++)
            camera.Update(new AppTime { FrameTime = Frame });

        var changes = camera.Owner.ChangeCount;
        for (var frame = 0; frame < 60; frame++)
            camera.Update(new AppTime { FrameTime = Frame });

        Assert.That(camera.Owner.ChangeCount, Is.EqualTo(changes));
    }
}
