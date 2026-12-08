using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary><see cref="Camera.Zenith"/> and <see cref="Camera.Ground"/>: a camera keeps its horizon level by its zenith,
/// turns with it, and never stands below its ground.</summary>
[TestFixture]
public class CameraZenithTests
{
    private static readonly WorldPosition Pivot = new(3, -1, 4);
    private static readonly Vector3F Tilted = Vector3F.Normalize(new Vector3F(0.6f, -1f, 0.3f));

    [Test]
    public void TheZenith_IsTheWorldsUp_UntilSaidOtherwise()
    {
        Assert.That(NewCamera().Zenith, Is.EqualTo(-Vector3F.UnitY));
    }

    [Test]
    public void AZenithOfNoLength_IsRefused()
    {
        var camera = NewCamera();

        Assert.Throws<ArgumentException>(() => camera.Zenith = Vector3F.Zero);
        Assert.Throws<ArgumentException>(() => camera.Zenith = new Vector3F(float.NaN, 0, 0));
    }

    // A level camera whose zenith turns - nearing a planet - is level by the new one, still looking the same way: what it
    // looks at stays where it is on the screen.
    [Test]
    public void ALevelCamera_StaysLevelByANewZenith_LookingTheSameWay()
    {
        var camera = NewCamera();
        camera.Orbit(Pivot, 20, 30, CameraOrbitStyle.Turntable);
        var forward = ForwardOf(camera);

        camera.Zenith = Tilted;

        Assert.Multiple(() =>
        {
            Assert.That(Vector3F.Dot(RightOf(camera), Tilted), Is.EqualTo(0).Within(1e-4), "the horizon level");
            Assert.That(Vector3F.Dot(ForwardOf(camera), forward), Is.EqualTo(1).Within(1e-5), "looking the same way");
            Assert.That(Vector3F.Dot(ViewDownOf(camera), Tilted), Is.LessThan(0), "right side up");
        });
    }

    [Test]
    public void ACameraRolledByHand_KeepsLeaning_UnderANewZenith()
    {
        var camera = NewCamera();
        camera.RotateForward(30);
        var forward = ForwardOf(camera);

        camera.Zenith = Tilted;

        Assert.Multiple(() =>
        {
            Assert.That(Vector3F.Dot(ForwardOf(camera), forward), Is.EqualTo(1).Within(1e-5), "looking the same way");
            Assert.That(MathF.Abs(Vector3F.Dot(RightOf(camera), Tilted)), Is.GreaterThan(0.3f), "still leaning");
        });
    }

    // Looking straight down, which way is level turns as fast as the zenith wobbles: the camera only rolls with the
    // zenith's turn about the way it looks, next to nothing - never spins.
    [Test]
    public void ACameraLookingStraightDown_DoesNotSpin_AsTheZenithWobbles()
    {
        var camera = NewCamera();
        camera.Orbit(Pivot, 80, 0, CameraOrbitStyle.Turntable);
        var down = ViewDownOf(camera);
        var most = 0f;

        // The zenith goes round a cone five degrees wide, a degree of the way round a step.
        var cone = float.DegreesToRadians(5f);
        for (var step = 0; step <= 360; step++)
        {
            var round = float.DegreesToRadians(step);
            camera.Zenith = new Vector3F(MathF.Sin(cone) * MathF.Cos(round), -MathF.Cos(cone), MathF.Sin(cone) * MathF.Sin(round));
            var turned = MathF.Acos(Math.Clamp(Vector3F.Dot(ViewDownOf(camera), down), -1f, 1f));
            most = MathF.Max(most, float.RadiansToDegrees(turned));
        }

        Assert.That(most, Is.LessThan(10f));
    }

    // A camera upside down by its new zenith - a trackball took it over - is left so, not turned over at once.
    [Test]
    public void ACameraUpsideDown_IsNotTurnedOver_ByANewZenith()
    {
        var camera = NewCamera();
        camera.Orbit(Pivot, 180, 0, CameraOrbitStyle.Trackball);
        var down = ViewDownOf(camera);

        camera.Zenith = Vector3F.Normalize(new Vector3F(0.05f, -1, 0));

        Assert.That(Vector3F.Dot(ViewDownOf(camera), down), Is.GreaterThan(0.99f));
    }

    [Test]
    public void ATurntable_KeepsTheHorizonLevel_ByTheZenith_AndStopsShortOfItsPole()
    {
        var camera = NewCamera();
        camera.Zenith = Tilted;

        for (var i = 0; i < 20; i++)
            camera.Orbit(Pivot, 15, 7, CameraOrbitStyle.Turntable);

        Assert.Multiple(() =>
        {
            Assert.That(Vector3F.Dot(RightOf(camera), Tilted), Is.EqualTo(0).Within(1e-4), "the horizon level");
            Assert.That(MathF.Abs(Vector3F.Dot(ForwardOf(camera), Tilted)), Is.LessThan(1f), "never straight down");
            Assert.That(Vector3F.Dot(ViewDownOf(camera), Tilted), Is.LessThanOrEqualTo(0), "never upside down");
        });
    }

    [Test]
    public void Level_StandsTheCameraUpright_ByTheZenith()
    {
        var camera = NewCamera();
        camera.Zenith = Tilted;
        camera.Orbit(Pivot, 40, 0, CameraOrbitStyle.Trackball);
        camera.Orbit(Pivot, 0, 50, CameraOrbitStyle.Trackball);
        Assume.That(MathF.Abs(Vector3F.Dot(RightOf(camera), Tilted)), Is.GreaterThan(0.05f), "the trackball rolled it");

        camera.Level();
        Frames(camera, camera.ProjectionTransitionTime * 2);

        Assert.That(Vector3F.Dot(RightOf(camera), Tilted), Is.EqualTo(0).Within(1e-4));
    }

    [Test]
    public void ACameraBelowItsGround_IsLiftedOntoIt_AlongItsZenith()
    {
        var camera = NewCamera();
        // Up is minus Y: the ground twelve metres over the camera.
        camera.Ground = new WorldPosition(5, -12, 7);

        Frames(camera, 20);

        Assert.That(camera.Owner.Transform.Position, Is.EqualTo(new WorldPosition(0, -12, -10)));
    }

    // Flown slantwise into the ground, the camera stops where its way met it, as against a wall - it does not slide on.
    [Test]
    public void ACameraMovedIntoItsGround_StopsWhereItsWayMetIt()
    {
        var camera = NewCamera();
        // Up is minus Y: the ground ten metres over the camera's start, which stands five over it.
        camera.Ground = new WorldPosition(0, -10, 0);
        camera.Owner.Transform.Position = new WorldPosition(0, -15, -10);
        Frames(camera, 20);

        camera.Owner.Transform.Position = new WorldPosition(0, -5, 0);
        Frames(camera, 20);

        Assert.That(Vector3<double>.Distance(camera.Owner.Transform.Position.ToVector(), new Vector3<double>(0, -10, -5)),
            Is.LessThan(1e-9));
    }

    [Test]
    public void ACameraOverItsGround_OrWithNone_StaysWhereItIs()
    {
        var over = NewCamera();
        over.Ground = new WorldPosition(0, 3, 0);
        var free = NewCamera();

        Frames(over, 20);
        Frames(free, 20);

        Assert.Multiple(() =>
        {
            Assert.That(over.Owner.Transform.Position, Is.EqualTo(new WorldPosition(0, 0, -10)));
            Assert.That(free.Owner.Transform.Position, Is.EqualTo(new WorldPosition(0, 0, -10)));
        });
    }

    private static Matrix4x4F ViewOf(Camera camera) => Matrix4x4.CreateFromQuaternion<float>(camera.Rotation);

    private static Vector3F RightOf(Camera camera)
    {
        var view = ViewOf(camera);
        return new Vector3F(view.M11, view.M21, view.M31);
    }

    private static Vector3F ViewDownOf(Camera camera)
    {
        var view = ViewOf(camera);
        return new Vector3F(view.M12, view.M22, view.M32);
    }

    private static Vector3F ForwardOf(Camera camera)
    {
        var view = ViewOf(camera);
        return new Vector3F(view.M13, view.M23, view.M33);
    }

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
        entity.Transform.Position = new WorldPosition(0, 0, -10);
        camera.Update(new AppTime());
        return camera;
    }
}
