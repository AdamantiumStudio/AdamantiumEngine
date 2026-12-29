using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A camera on what an animation moves goes along in the same frame: it sees it where it saw it before.</summary>
[TestFixture]
public class CamerasOnAnimationsTests
{
    private const double JumpAtSeconds = 2;
    private const float JumpMeters = 50;
    private const double FrameSeconds = 1.0 / 60;

    private TestUniverse universe;
    private TestOutput output;
    private Camera camera;
    private Entity node;
    private TransformService transforms;
    private double time;

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        output = new TestOutput();
        universe.Add(output);
        var entity = new CameraTemplate().BuildEntity(null, "Camera", new WorldPosition(0, 0, -10),
            Vector3<double>.ForwardLH, -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        camera = entity.GetComponent<Camera>();
        output.Camera = camera;
        universe.EntityWorld.EntityManager.AddEntity(entity);

        var model = new Entity(null, "Model");
        node = new Entity(model, "Node");
        var there = new Vector3F(JumpMeters, 0, 0);
        var animation = new AnimationComponent();
        animation.Targets["node"] = node;
        animation.Animations["node"] = new SceneData.FrameCollection
        {
            new SceneData.KeyFrame(Vector3F.One, Vector3F.Zero, QuaternionF.Identity, InterpolationType.Step),
            new SceneData.KeyFrame(Vector3F.One, there, QuaternionF.Identity) { TimeStamp = JumpAtSeconds },
            new SceneData.KeyFrame(Vector3F.One, there, QuaternionF.Identity) { TimeStamp = JumpAtSeconds * 2 }
        };
        model.AddComponent(animation);
        universe.EntityWorld.EntityManager.AddEntity(model);
        transforms = new TransformService(universe.EntityWorld);
        transforms.Initialize();
        time = 0;
    }

    [Test]
    public void ACameraFollowingAnAnimatedNode_SeesItInPlace_AsItIsMoved([Values] bool locked)
    {
        Frame();
        camera.SetThirdPersonCamera(node, Vector3F.Zero, locked ? CameraType.ThirdPersonLocked : CameraType.ThirdPersonFree,
            distanceToObject: 10);
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, node);
        while (time < JumpAtSeconds - FrameSeconds * 2)
        {
            Frame();
        }

        var before = DrawnAt(node);
        while (node.Transform.WorldPosition.X < JumpMeters / 2)
        {
            Assert.That(time, Is.LessThan(JumpAtSeconds * 2), "the clip never moved the node");
            Frame();
        }

        Assert.That((DrawnAt(node) - before).Length(), Is.LessThan(1e-3f), $"seen at {before}, then at {DrawnAt(node)}");
    }

    private Vector3F DrawnAt(Entity entity) => entity.Transform.GetMetadata(camera).WorldMatrixF.TranslationVector;

    private void Frame()
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        output.Frame();
        transforms.Update(new AppTime { FrameTime = FrameSeconds, TotalTime = TimeSpan.FromSeconds(time) });
        time += FrameSeconds;
    }
}
