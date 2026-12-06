extern alias engine;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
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

/// <summary>A camera's lens wet (<see cref="Camera.WetLens"/>) shows drops over the frame the scene is seen in, with
/// no validation error; a dry lens leaves the frame as it is.</summary>
[TestFixture]
public class LensDropsTests
{
    private const uint Size = 96;
    private const int Frames = 3;

    private Universe _universe;
    private OffscreenOutput _output;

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
    public void AWetLens_ShowsDropsOverTheFrame(MSAALevel samples, bool highDynamicRange)
    {
        MakeUniverse(samples);
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = highDynamicRange;
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { DiffuseColor = new Vector4F(0.9f, 0.3f, 0.1f, 1) });
        _universe.EntityWorld.EntityManager.AddEntity(cube, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var dry = Pixels($"lens-dry-{samples}-{highDynamicRange}.png");
        RunFrame();
        var dryAgain = Pixels($"lens-dry-again-{samples}-{highDynamicRange}.png");
        var before = VulkanInstance.RecentValidationMessages.ToArray();

        _output.Camera.WetLens();
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var wet = Pixels($"lens-wet-{samples}-{highDynamicRange}.png");
        var said = VulkanInstance.RecentValidationMessages.Except(before).ToArray();
        var changed = Enumerable.Range(0, wet.Length).Count(i => wet[i] != dry[i]);
        Assert.Multiple(() =>
        {
            Assert.That(dryAgain, Is.EqualTo(dry), "a dry lens leaves the frame as it is");
            Assert.That(changed, Is.GreaterThan(wet.Length / 100), "drops over the frame");
            Assert.That(said, Is.Empty, "no validation error");
        });
    }

    // The universe measures its frames' time itself, so the drops dry in seconds as they pass.
    [Test]
    public void AWetLens_DriesInItsSeconds()
    {
        MakeUniverse(MSAALevel.X4);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { DiffuseColor = new Vector4F(0.9f, 0.3f, 0.1f, 1) });
        _universe.EntityWorld.EntityManager.AddEntity(cube, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var dry = Pixels("lens-before-wet.png");
        _output.Camera.WetLens();
        RunFrame();
        var wet = Pixels("lens-just-wet.png");
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < ForwardPlusRenderingProcessor.LensDropsDrySeconds + 0.5)
        {
            RunFrame();
            Thread.Sleep(50);
        }

        RunFrame();
        var dried = Pixels("lens-dried.png");
        Assert.Multiple(() =>
        {
            Assert.That(wet, Is.Not.EqualTo(dry), "drops while wet");
            Assert.That(dried, Is.EqualTo(dry), "none once dry");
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
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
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
