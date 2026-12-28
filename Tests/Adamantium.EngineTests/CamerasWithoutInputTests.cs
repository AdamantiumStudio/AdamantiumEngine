using System;
using System.Linq;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A scene with nothing steering it - no <see cref="InputService"/> in its universe - is seen all the same: its
/// cameras are updated each frame with what is placed for them.</summary>
[TestFixture]
public class CamerasWithoutInputTests
{
    private TestUniverse universe;
    private TestOutput output;
    private Camera camera;
    private TransformService transforms;

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        output = new TestOutput();
        universe.Add(output);
        camera = Add("Camera");
        output.Camera = camera;
        transforms = new TransformService(universe.EntityWorld);
        transforms.Initialize();
    }

    [Test]
    public void ATurnedCamera_LooksWhereItIsTurned()
    {
        Frame();
        var before = camera.ViewMatrix;

        camera.Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, 0.5f);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(camera.ViewMatrix, Is.Not.EqualTo(before));
            Assert.That(camera.ViewMatrix, Is.EqualTo(Matrix4x4.CreateFromQuaternion<float>(camera.Rotation)));
        });
    }

    [Test]
    public void ACameraNoOutputLooksThrough_IsUpdatedToo()
    {
        var idle = Add("Idle");
        Frame();

        idle.Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, 0.5f);
        Frame();

        Assert.That(idle.ViewMatrix, Is.EqualTo(Matrix4x4.CreateFromQuaternion<float>(idle.Rotation)));
    }

    [Test]
    public void OneCameraInTwoOutputs_IsUpdatedOnceAFrame()
    {
        universe.Add(new TestOutput { Camera = camera });
        camera.TellSurface(5);

        Frame();

        Assert.That(camera.SurfaceDistance, Is.EqualTo(5), "a second update would have forgotten what was told");
    }

    [Test]
    public void AFreeCameraUnderAnEntity_StaysUnderIt_AndGoesAndTurnsWithIt()
    {
        var host = Host();
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, host);
        Frames(30);
        var thing = new Vector3<double>(3, -1, 8);
        var seen = Seen(host, thing);

        host.Transform.Position = new WorldPosition(-400, 70, 2500);
        host.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(
            Vector3<double>.Normalize(new Vector3<double>(0.3, -1, 0.5)), 1.1);
        Frame();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(camera.Owner.Owner, Is.SameAs(host));
            Assert.That((Seen(host, thing) - seen).Length(), Is.LessThan(1e-4), "seen as before");
        });
    }

    [Test]
    public void AFreeCameraUnderAnEntity_TurnedByHand_LooksThatWayAsItsHostTurns()
    {
        var host = Host();
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, host);
        Frames(30);
        camera.RotateRelativeXY(20, 35);
        Frame();
        var thing = new Vector3<double>(3, -1, 8);
        var seen = Seen(host, thing);

        for (var frame = 1; frame <= 30; frame++)
        {
            host.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.UnitY, 0.05 * frame);
            Frame();
        }

        Assert.That((Seen(host, thing) - seen).Length(), Is.LessThan(1e-4));
    }

    [Test]
    public void AFreeCameraUnderAnEntity_IsWrittenAsItLooksFromThere()
    {
        var host = Host();
        host.AddComponent(new SpawnPoint());
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, host);
        Frames(30);
        camera.RotateRelativeXY(20, 35);
        Frames(2);
        var written = SceneCapture.Capture(camera.Owner.Scene).Cameras.Single().Rotation;

        host.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.UnitY, 0.7);
        Frames(2);
        var after = SceneCapture.Capture(camera.Owner.Scene).Cameras.Single().Rotation;

        Assert.That(Math.Abs(Quaternion<double>.Dot(after, written)), Is.EqualTo(1).Within(1e-9));
    }

    [Test]
    public void ACameraSetFreeFromWhatItFollowed_ComesOffItWhereItStands()
    {
        var host = Host();
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, host);
        camera.SetThirdPersonCamera(host, Vector3F.Zero, CameraType.ThirdPersonFree, distanceToObject: 7);
        Frames(30);
        var stood = camera.Owner.Transform.WorldPosition;

        camera.SetFreeCamera();
        Frame();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(camera.Owner.Owner, Is.Null);
            Assert.That((camera.Owner.Transform.WorldPosition - stood).Length(), Is.LessThan(1e-6));
        });
    }

    [Test]
    public void ACameraSetFreeOnItsHost_StaysUnderIt()
    {
        var host = Host();
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, host);
        camera.SetThirdPersonCamera(host, Vector3F.Zero, CameraType.ThirdPersonFree, distanceToObject: 7);
        Frames(30);
        var stood = camera.Owner.Transform.WorldPosition;
        var looked = camera.ViewMatrix;

        camera.SetFreeOnHost();
        Frame();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(camera.Owner.Owner, Is.SameAs(host));
            Assert.That((camera.Owner.Transform.WorldPosition - stood).Length(), Is.LessThan(1e-6));
            Assert.That(Matrix4x4F.Subtract(camera.ViewMatrix, looked).M33, Is.EqualTo(0).Within(1e-5));
        });
    }

    private Entity Host()
    {
        var host = new Entity(null, "Host");
        host.Transform.Position = new WorldPosition(10, 0, 0);
        universe.EntityWorld.EntityManager.AddEntity(host);
        Frame();
        return host;
    }

    private Vector3<double> Seen(Entity host, Vector3<double> onHost)
    {
        var point = new WorldPosition(Vector3<double>.TransformCoordinate(onHost, host.Transform.GetWorldMatrix()));
        return Vector3<double>.TransformNormal(point - camera.WorldPosition, camera.ViewMatrix.As<double>());
    }

    private Camera Add(string name)
    {
        var entity = new CameraTemplate().BuildEntity(null, name, new WorldPosition(0, 0, -10),
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        universe.EntityWorld.EntityManager.AddEntity(entity);
        return entity.GetComponent<Camera>();
    }

    private void Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
            Frame();
    }

    private void Frame()
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        output.Frame();
        transforms.Update(new AppTime { FrameTime = 1.0 / 60 });
    }
}
