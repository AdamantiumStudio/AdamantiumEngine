using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A free camera under an entity flies in the world as one on its own does, however its host stands.</summary>
[TestFixture]
public class CameraUnderHostTests
{
    private static readonly WorldPosition Stands = new(7e9, -3e5, 2e9);

    [Test]
    public void FlownForward_ItGoesThatFarAlongItsView()
    {
        var camera = NewCamera(out _);
        var from = camera.WorldPosition;
        var along = (Vector3<double>)camera.Forward;

        camera.TranslateForward(12);
        camera.Update(new AppTime { FrameTime = 1.0 / 60 });

        Assert.That((camera.WorldPosition - from - along * 12).Length(), Is.LessThan(1e-4));
    }

    [Test]
    public void SentToAPlaceInTheWorld_ItComesThere_StillUnderItsHost()
    {
        var camera = NewCamera(out var host);
        var goal = Stands + new Vector3<double>(40, -15, 90);

        camera.MoveTo(goal, 300);
        for (var frame = 0; frame < 40; frame++)
            camera.Update(new AppTime { FrameTime = 1.0 / 60 });

        Assert.Multiple(() =>
        {
            Assert.That((camera.WorldPosition - goal).Length(), Is.LessThan(1e-4));
            Assert.That(camera.Owner.Owner, Is.SameAs(host));
            Assert.That(camera.LeavesHost, Is.False);
        });
    }

    [Test]
    public void TurnedAboutAPoint_ItStaysThatFarFromIt()
    {
        var camera = NewCamera(out _);
        var pivot = Stands + new Vector3<double>(5, 0, 30);
        var away = (camera.WorldPosition - pivot).Length();

        Assert.That(camera.CanOrbit, Is.True);
        camera.Orbit(pivot, 10, 25, CameraOrbitStyle.Turntable);
        camera.Update(new AppTime { FrameTime = 1.0 / 60 });

        Assert.That((camera.WorldPosition - pivot).Length(), Is.EqualTo(away).Within(1e-4));
    }

    [Test]
    public void TurnedToAnotherSide_ItLooksThatWayAfterTheTurn()
    {
        var camera = NewCamera(out _);
        var side = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, 1.2f);

        camera.RotateAroundSelectedObject(side, 200);
        for (var frame = 0; frame < 40; frame++)
            camera.Update(new AppTime { FrameTime = 1.0 / 60 });

        Assert.That(MathF.Abs(QuaternionF.Dot(camera.Rotation, side)), Is.EqualTo(1).Within(1e-5));
    }

    private static Camera NewCamera(out Entity host)
    {
        host = new Entity(null, "Host");
        host.Transform.Position = Stands;
        host.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(
            Vector3<double>.Normalize(new Vector3<double>(0.3, -1, 0.5)), 1.1);
        host.Transform.ScaleFactor = new Vector3F(3);
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        new Entity(host, "Camera").AddComponent(camera);
        camera.Owner.Transform.Position = new WorldPosition(1, 2, -4);
        camera.Update(new AppTime());
        camera.RotateRelativeXY(20, 35);
        camera.Update(new AppTime { FrameTime = 1.0 / 60 });
        return camera;
    }
}
