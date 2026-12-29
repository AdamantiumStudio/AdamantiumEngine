using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary><see cref="Camera.Zenith"/> and <see cref="Camera.Ground"/>: a camera turned by hand keeps its horizon level
/// by its zenith, is never turned by a new one, and never stands below its ground.</summary>
[TestFixture]
public class CameraZenithTests
{
    private static readonly WorldPosition Pivot = new(3, -1, 4);
    private static readonly Vector3F Tilted = Vector3F.Normalize(new Vector3F(0.6f, -1f, 0.3f));

    [Test]
    public void WithNoZenith_LevelIsByTheWorldsUp()
    {
        var camera = LeveledOn(Vector3F.UnitX);
        LetGo(camera);
        Assume.That(MathF.Abs(RightOf(camera).Y), Is.GreaterThan(0.5f), "gone from a planet's side, it keeps that side's up");

        camera.Level();
        Frames(camera, camera.ProjectionTransitionTime * 2);

        Assert.Multiple(() =>
        {
            Assert.That(camera.Zenith, Is.Null);
            Assert.That(RightOf(camera).Y, Is.EqualTo(0).Within(1e-4f));
            Assert.That(ViewDownOf(camera).Y, Is.GreaterThan(0));
        });
    }

    [Test]
    public void AZenithOfNoLength_IsRefused()
    {
        var camera = NewCamera();

        Assert.Throws<ArgumentException>(() => camera.Zenith = Vector3F.Zero);
        Assert.Throws<ArgumentException>(() => camera.Zenith = new Vector3F(float.NaN, 0, 0));
    }

    // A new zenith - nearing a planet - never turns the camera itself, however it stands: level, rolled by hand, looking
    // straight down or upside down; it looks on as it looked, and frames after it change nothing either.
    [Test]
    public void ANewZenith_NeverTurnsTheCamera([Values(0, 1, 2, 3)] int stance)
    {
        var camera = NewCamera();
        switch (stance)
        {
            case 0: camera.Orbit(Pivot, 20, 30, CameraOrbitStyle.Turntable); break;
            case 1: camera.RotateForward(30); break;
            case 2: camera.Orbit(Pivot, 89, 0, CameraOrbitStyle.Turntable); break;
            default: camera.Orbit(Pivot, 180, 0, CameraOrbitStyle.Trackball); break;
        }

        var rotation = camera.Rotation;
        camera.Zenith = Tilted;
        Frames(camera, 500);

        Assert.That(MathF.Abs(QuaternionF.Dot(camera.Rotation, rotation)), Is.EqualTo(1).Within(1e-6));
    }

    [Test]
    public void ATurntable_KeepsTheHorizonLevel_ByTheZenith_AndStopsShortOfItsPole()
    {
        var camera = NewCamera();
        camera.Zenith = Tilted;
        camera.Level();
        Frames(camera, camera.ProjectionTransitionTime * 2);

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

    private static readonly Vector3F[] PlacesOnAPlanet =
    [
        Vector3F.UnitY, Vector3F.UnitX, -Vector3F.UnitZ, Vector3F.Normalize(new Vector3F(0.5f, 0.8f, -0.2f)), Tilted
    ];

    // Leveled on a planet - at its bottom, its side - and flown off it, the camera turns just as it turned there.
    [TestCaseSource(nameof(PlacesOnAPlanet))]
    public void ACameraGoneFromAPlanet_TurnsAsItDidOnIt(Vector3F up)
    {
        var staying = LeveledOn(up);
        var gone = LeveledOn(up);
        LetGo(gone);

        for (var i = 0; i < 40; i++)
        {
            staying.RotateRelativeXY(i < 20 ? 2 : -3, 7);
            gone.RotateRelativeXY(i < 20 ? 2 : -3, 7);
            Frames(staying, 10);
            gone.TellSurface(1e6);
            Frames(gone, 10);
        }

        Assert.That(MathF.Abs(QuaternionF.Dot(gone.Rotation, staying.Rotation)), Is.EqualTo(1).Within(1e-5));
    }

    // Set to look some other way in space, by the orientation gizmo or a file, the camera turns toward its own right.
    [Test]
    public void ACameraTurnedElsewhereInSpace_TurnsTowardItsOwnRight([Values(0f, 30f, 90f, 180f)] float roll)
    {
        var camera = NewCamera();
        camera.TellSurface(1e9);
        camera.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitZ, float.DegreesToRadians(roll));
        camera.Update(new AppTime { FrameTime = 1.0 / 60 });
        var right = RightOf(camera);
        var down = ViewDownOf(camera);

        camera.RotateRelativeXY(0, -5);

        Assert.Multiple(() =>
        {
            Assert.That(Vector3F.Dot(ForwardOf(camera), right), Is.EqualTo(MathF.Sin(float.DegreesToRadians(5))).Within(1e-4));
            Assert.That(Vector3F.Dot(ForwardOf(camera), down), Is.EqualTo(0).Within(1e-4));
        });
    }

    // With no planet about, turning goes about the world's vertical however the camera stood before.
    [Test]
    public void InAnOrdinaryScene_TurningGoesAboutTheWorldsVertical([Values(0, 1, 2, 3)] int before)
    {
        var camera = NewCamera();
        switch (before)
        {
            case 0:
                camera.SetFreeCamera(default, Vector3<double>.UnitY, -Vector3<double>.UnitZ);
                break;
            case 1:
                camera.RotateForward(50);
                camera.RotateRelativeXY(0, 1);
                camera.RotateForward(-40);
                break;
            case 2:
                camera.RotateForward(20);
                camera.RotateRelativeXY(75, 0);
                break;
            default:
                camera.Orbit(Pivot, 120, 0, CameraOrbitStyle.Trackball);
                break;
        }

        Frames(camera, 20);
        var right = RightOf(camera).Y;
        var forward = ForwardOf(camera).Y;

        camera.RotateRelativeXY(0, 35);

        Assert.Multiple(() =>
        {
            Assert.That(RightOf(camera).Y, Is.EqualTo(right).Within(1e-4));
            Assert.That(ForwardOf(camera).Y, Is.EqualTo(forward).Within(1e-4));
        });
    }

    // Off a planet, then turned to the world's axes by the orientation gizmo: it turns by the world's vertical again.
    [Test]
    public void GoneFromAPlanet_AndTurnedToTheWorldsAxes_ItTurnsAboutTheWorldsVertical([Values] bool side)
    {
        var camera = LeveledOn(side ? Vector3F.UnitX : Vector3F.Normalize(new Vector3F(1, -1, 0)));
        LetGo(camera);
        camera.RotateRelativeXY(0, 20);
        camera.Rotation = QuaternionF.Conjugate(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, MathF.PI / 2));
        camera.TellSurface(1e6);
        Frames(camera, 10);

        camera.RotateRelativeXY(0, 35);

        Assert.Multiple(() =>
        {
            Assert.That(RightOf(camera).Y, Is.EqualTo(0).Within(1e-4));
            Assert.That(ForwardOf(camera).Y, Is.EqualTo(0).Within(1e-4));
        });
    }

    // Rolled by hand over a planet, it turns in space with that roll as it did there.
    [Test]
    public void RolledOnAPlanet_AndGone_ItTurnsAsItDidOnIt()
    {
        var staying = LeveledOn(Vector3F.UnitX);
        var gone = LeveledOn(Vector3F.UnitX);
        staying.RotateForward(20);
        gone.RotateForward(20);
        LetGo(gone);

        staying.RotateRelativeXY(10, 60);
        gone.RotateRelativeXY(10, 60);

        Assert.That(MathF.Abs(QuaternionF.Dot(gone.Rotation, staying.Rotation)), Is.EqualTo(1).Within(1e-5));
    }

    // Sent from near the ground to a place high over another: it turns about that place's up, not the one it left.
    [Test]
    public void SentFarOverAnotherPlace_ItTurnsAboutThatPlacesUp([Values] bool north)
    {
        var camera = LeveledOn(Vector3F.UnitX);
        var up = Vector3F.Normalize(new Vector3F(1, 0, 0.6f));
        var forward = north
            ? -Vector3F.UnitY
            : Vector3F.Normalize(Vector3F.Cross(up, Vector3F.Normalize(new Vector3F(0.2f, 1, 0.1f))));
        camera.SetFreeCamera(default, forward.As<double>(), -up.As<double>());
        camera.SetVertical(up);
        LetGo(camera);

        camera.RotateRelativeXY(0, 70);

        Assert.Multiple(() =>
        {
            Assert.That(Vector3F.Dot(RightOf(camera), up), Is.EqualTo(0).Within(1e-4));
            Assert.That(Vector3F.Dot(ForwardOf(camera), up), Is.EqualTo(0).Within(1e-4));
        });
    }

    // Rolled in space little by little with the look held, at a high frame rate: it turns toward its own right all along.
    [Test]
    public void RolledWhileItTurns_ItTurnsTowardItsOwnRight()
    {
        var camera = LeveledOn(Vector3F.UnitX);
        LetGo(camera);
        for (var i = 0; i < 300; i++)
        {
            camera.RotateRelativeXY(0, 0);
            camera.RotateForward(0.2f);
            camera.TellSurface(1e6);
            Frames(camera, 10);
        }

        var down = ViewDownOf(camera);
        camera.RotateRelativeXY(0, 20);

        Assert.That(Vector3F.Dot(ForwardOf(camera), down), Is.EqualTo(0).Within(1e-4));
    }

    // Seen from the top in a scene with a planet: the sideways drag spins the map, the horizon stays level.
    [Test]
    public void SeenFromTheTop_WithAPlanetAbout_ItTurnsAboutTheWorldsVertical()
    {
        var camera = NewCamera();
        camera.SetFreeCamera(default, Vector3<double>.UnitY, -Vector3<double>.UnitZ);
        camera.TellSurface(1e6);
        Frames(camera, 10);

        camera.RotateRelativeXY(0, 35);

        Assert.That(RightOf(camera).Y, Is.EqualTo(0).Within(1e-4));
    }

    private static Camera LeveledOn(Vector3F up)
    {
        var camera = NewCamera();
        camera.Zenith = up;
        camera.RotateForward(1);
        camera.RotateRight(10);
        camera.Level();
        Frames(camera, camera.ProjectionTransitionTime * 2);
        return camera;
    }

    private static void LetGo(Camera camera)
    {
        camera.Zenith = null;
        camera.TellSurface(1e6);
        Frames(camera, 10);
    }

    [Test]
    public void ACameraBelowItsGround_IsLiftedOntoIt_AlongItsZenith()
    {
        var camera = NewCamera();
        // Up is minus Y: the ground twelve meters over the camera.
        camera.Ground = new WorldPosition(5, -12, 7);

        Frames(camera, 20);

        Assert.That(camera.Owner.Transform.Position, Is.EqualTo(new WorldPosition(0, -12, -10)));
    }

    // Flown slantwise into the ground, the camera slides along it: what of each push goes along the ground is used, what
    // goes into it is not.
    [Test]
    public void ACameraMovedIntoItsGround_SlidesAlongIt()
    {
        var camera = NewCamera();
        // Up is minus Y: the ground ten meters over the camera's start; the camera stands five over it.
        camera.Ground = new WorldPosition(0, -10, 0);
        var stood = new WorldPosition(0, -15, -10);
        camera.Owner.Transform.Position = stood;
        Frames(camera, 20);

        for (var push = 0; push < 30; push++)
        {
            camera.Owner.Transform.Position += new Vector3<double>(0, 2, 2);
            Frames(camera, 20);
        }

        Assert.That(camera.Owner.Transform.Position, Is.EqualTo(new WorldPosition(0, -10, 50)));
    }

    // The ground risen over the camera - a crust remade - it is lifted straight up onto it, its own move preserved.
    [Test]
    public void TheGroundRisenOverTheCamera_LiftsItStraightUp()
    {
        var camera = NewCamera();
        camera.Ground = new WorldPosition(0, 5, 0);
        Frames(camera, 20);

        camera.Ground = new WorldPosition(0, -12, 0);
        camera.Owner.Transform.Position += new Vector3<double>(4, 0, 0);
        Frames(camera, 20);

        Assert.That(camera.Owner.Transform.Position, Is.EqualTo(new WorldPosition(4, -12, -10)));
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
