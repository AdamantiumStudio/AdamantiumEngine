extern alias engine;
using System.Linq;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Templates;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>What is drawn into the scene's light is handed the depth the scene's opaque surfaces left: copied to one
/// sample a pixel - resolved from many, or copied from one - with no validation error.</summary>
[TestFixture]
public class SceneDepthTests
{
    private const uint Size = 64;
    private const int Frames = 3;

    private Universe _universe;
    private OffscreenOutput _output;

    [TearDown]
    public void ShutDown()
    {
        _universe?.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [TestCase(MSAALevel.X4)]
    [TestCase(MSAALevel.None)]
    public void ADrawingIntoTheSceneLight_IsHandedTheDepthDrawnBeforeIt(MSAALevel samples)
    {
        MakeUniverse(samples);
        var recording = _universe.EntityWorld.CreateService<SceneDepthRecordingService>(_universe.EntityWorld);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { DiffuseColor = Vector4F.One });
        _universe.EntityWorld.EntityManager.AddEntity(cube, _universe.EntityWorld.MainScene);
        var before = VulkanInstance.RecentValidationMessages.ToArray();

        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var said = VulkanInstance.RecentValidationMessages.Except(before).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(recording.Handed, Is.Not.Empty, "the drawing was drawn");
            Assert.That(recording.Handed, Has.All.Not.Null, "a depth each time");
            var depth = recording.Handed.Last();
            Assert.That(depth.Width, Is.EqualTo(Size));
            Assert.That(depth.Height, Is.EqualTo(Size));
            Assert.That(depth.MSAALevel, Is.EqualTo(MSAALevel.None), "one sample a pixel");
            Assert.That(said, Is.Empty, "no validation error");
        });
    }

    private void MakeUniverse(MSAALevel samples)
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size, samples);
        _universe.AddOutput(_output);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(_output);
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor { Ambient = Vector3F.One });
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -6);
        eye.SetFreeLookAt(WorldPosition.Zero);
    }

    // The input service updates the editor's cameras; this universe has none.
    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }
}
