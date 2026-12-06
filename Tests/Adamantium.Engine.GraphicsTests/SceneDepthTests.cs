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

    // In a high dynamic range, the scene's light is entered from the frame's rendering: the depth is resolved from the
    // scene's light, its rendering ending at the copy.
    [TestCase(MSAALevel.X4, false)]
    [TestCase(MSAALevel.None, false)]
    [TestCase(MSAALevel.X4, true)]
    [TestCase(MSAALevel.None, true)]
    public void ADrawingIntoTheSceneLight_IsHandedTheDepthDrawnBeforeIt(MSAALevel samples, bool highDynamicRange)
    {
        MakeUniverse(samples);
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = highDynamicRange;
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

    [Test]
    public void AWindowClosed_LetsTheDrawingsGoOfItsDevice()
    {
        MakeUniverse(MSAALevel.X4);
        var recording = _universe.EntityWorld.CreateService<SceneDepthRecordingService>(_universe.EntityWorld);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        Assume.That(recording.DrawnOn, Is.Not.Empty, "the drawing was drawn");
        Assert.That(recording.Released, Is.Empty, "nothing let go while the window is open");

        _universe.RemoveWindowByContext(_output);
        RunFrame();
        RunFrame();

        Assert.That(recording.Released, Is.EqualTo(new[] { recording.DrawnOn.Last() }),
            "the device it was drawn on, once");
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
