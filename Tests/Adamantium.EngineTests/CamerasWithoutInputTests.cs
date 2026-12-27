using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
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
    public void AFreeCameraUnderAnEntity_ComesOffItWhereItStands()
    {
        var host = new Entity(null, "Host");
        host.Transform.Position = new WorldPosition(10, 0, 0);
        universe.EntityWorld.EntityManager.AddEntity(host);
        Frame();
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, host);
        universe.EntityWorld.ForceUpdate();
        var stood = camera.Owner.Transform.WorldPosition;

        Frame();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(camera.Owner.Owner, Is.Null);
            Assert.That(stood.X, Is.EqualTo(10).Within(1e-6), "it stood where its host had it");
            Assert.That((camera.Owner.Transform.WorldPosition - stood).Length(), Is.LessThan(1e-6));
        });
    }

    private Camera Add(string name)
    {
        var entity = new CameraTemplate().BuildEntity(null, name, new WorldPosition(0, 0, -10),
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        universe.EntityWorld.EntityManager.AddEntity(entity);
        return entity.GetComponent<Camera>();
    }

    private void Frame()
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        output.Frame();
        transforms.Update(new AppTime { FrameTime = 1.0 / 60 });
    }
}
