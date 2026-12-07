extern alias engine;
using System.IO;
using System.Linq;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Templates;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A service drawing over the frame (<see cref="IOverFrameDrawing"/>) is handed a copy of the frame, one sample
/// a pixel and the output's size, while it says it draws, with the frame going on as it was and no validation error; it
/// is not asked to draw while it says it does not, and is told when the device it drew on is done with.</summary>
[TestFixture]
public class OverFrameDrawingTests
{
    private const uint Size = 96;
    private const int Frames = 3;

    private Universe _universe;
    private OffscreenOutput _output;
    private OverFrameService _service;

    [TearDown]
    public void ShutDown()
    {
        _universe?.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [TestCase(MSAALevel.X4, false)]
    [TestCase(MSAALevel.None, false)]
    [TestCase(MSAALevel.X4, true)]
    [TestCase(MSAALevel.None, true)]
    public void ADrawingOverTheFrame_IsHandedItsCopy_AndTheFrameGoesOnAsItWas(MSAALevel samples, bool highDynamicRange)
    {
        MakeUniverse(samples);
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = highDynamicRange;
        RunFrames();
        var untouched = Pixels($"over-frame-none-{samples}-{highDynamicRange}.png");
        var before = VulkanInstance.RecentValidationMessages.ToArray();

        _service.Draws = true;
        RunFrames();
        var copied = Pixels($"over-frame-copied-{samples}-{highDynamicRange}.png");
        var said = VulkanInstance.RecentValidationMessages.Except(before).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(_service.Frames, Has.Count.EqualTo(Frames), "handed a frame each frame");
            Assert.That(_service.Frames.Last().Width, Is.EqualTo(Size), "the output's width");
            Assert.That(_service.Frames.Last().Height, Is.EqualTo(Size), "the output's height");
            Assert.That(_service.Frames.Last().MSAALevel, Is.EqualTo(MSAALevel.None), "one sample a pixel");
            Assert.That(_service.Cameras, Has.All.SameAs(_output.Camera), "seen through the output's camera");
            Assert.That(copied, Is.EqualTo(untouched), "the frame goes on as it was, copied or not");
            Assert.That(said, Is.Empty, "no validation error");
        });
    }

    [Test]
    public void ADrawingThatDoesNotDraw_IsNotAsked()
    {
        MakeUniverse(MSAALevel.X4);
        RunFrames();
        Assert.That(_service.Frames, Is.Empty);
    }

    [Test]
    public void ADrawingThatDrew_IsToldItsDeviceIsDoneWith()
    {
        MakeUniverse(MSAALevel.None);
        _service.Draws = true;
        RunFrames();
        _universe.ShutDown();
        _universe = null;
        Assert.That(_service.Released, Has.Count.EqualTo(1));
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
        var world = _universe.EntityWorld;
        world.CreateService<TransformService>(world);
        _service = world.CreateService<OverFrameService>(world);
        _output = new OffscreenOutput(Size, Size, samples);
        _universe.AddOutput(_output);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(_output);
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor { Ambient = Vector3F.One });
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { DiffuseColor = new Vector4F(0.9f, 0.3f, 0.1f, 1) });
        world.EntityManager.AddEntity(cube, world.MainScene);
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
    }

    private void RunFrames()
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }
    }

    // The input service updates the editor's cameras; this universe has none.
    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }

    // The frame drawn last, as bytes of its pixels; saved beside the tests to look at.
    private byte[] Pixels(string savedAs)
    {
        using var picture = _output.ReadFrame();
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }
}
