extern alias engine;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A module's effect says how much of a directional light gets to a place, by what it uploads for the view: the
    // cube's top is lit red, by the engine's own passes.
    [Test]
    public void AModulesShading_SaysHowDirectionalLightReachesEverySurface()
    {
        var shading = _universe.EntityWorld.CreateService<SceneShadingService>(_universe.EntityWorld, "SceneShading.fx");
        var top = TopOfTheCubeInTheLight(new Material(), "forward-plus-scene-shading.png");

        Assert.Multiple(() =>
        {
            Assert.That(shading.Readied, Is.GreaterThan(0), "the module readies its views");
            Assert.That(top.X, Is.GreaterThan(150), "the top's red, let through");
            Assert.That(top.Y, Is.LessThan(top.X / 2), "the top's green, mostly held back");
        });
    }

    // A material of a module's technique is shaded by it, reading what its copy was uploaded.
    [Test]
    public void AMaterialsOwnShading_ShadesItsSurface()
    {
        _universe.EntityWorld.CreateService<SceneShadingService>(_universe.EntityWorld, "SceneShading.fx");
        var top = TopOfTheCubeInTheLight(new Material { Shading = new PlainShading(new Vector4F(0, 0, 1, 1)) },
            "forward-plus-material-shading.png");

        Assert.That(top, Is.EqualTo(new Vector3<int>(0, 0, 255)));
    }

    // With no module in the world, a material of a module's technique is lit by its lighting model.
    [Test]
    public void AMaterialsOwnShading_WithoutItsModule_IsItsLightingModels()
    {
        var shading = new PlainShading(new Vector4F(0, 0, 1, 1));
        var top = TopOfTheCubeInTheLight(new Material { Shading = shading }, "forward-plus-no-module.png");

        Assert.Multiple(() =>
        {
            Assert.That(top.X, Is.GreaterThan(150), "lit as any surface");
            Assert.That(shading.Uploads, Is.Zero, "nothing uploaded for no one to read");
        });
    }

    // A copy whose upload fails is drawn by its lighting model, and the rest of the scene with it.
    [Test]
    public void AMaterialsOwnShading_FailingToUpload_IsItsLightingModels()
    {
        _universe.EntityWorld.CreateService<SceneShadingService>(_universe.EntityWorld, "SceneShading.fx");
        var top = TopOfTheCubeInTheLight(new Material { Shading = new PlainShading(new Vector4F(0, 0, 1, 1)) { Fails = true } },
            "forward-plus-failed-upload.png");

        Assert.That(top.X, Is.GreaterThan(150), "lit as any surface");
    }

    // An effect that lacks the engine's passes is not taken: the scene is drawn by the engine's own.
    [Test]
    public void AModulesShading_WithoutTheEnginesPasses_IsRefused()
    {
        var shading = _universe.EntityWorld.CreateService<SceneShadingService>(_universe.EntityWorld, "AtomicAppend.fx");
        var top = TopOfTheCubeInTheLight(new Material(), "forward-plus-refused-shading.png");

        Assert.Multiple(() =>
        {
            Assert.That(shading.Readied, Is.Zero);
            Assert.That(top.X, Is.GreaterThan(150));
            Assert.That(top.Y, Is.EqualTo(top.X), "white light on a grey cube");
        });
    }

    private Vector3<int> TopOfTheCubeInTheLight(Material material, string savedAs)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -12, -16);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var light = new LightTemplate().BuildEntity(null, "Light", LightType.Directional);
        light.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        lights.AddLight(light);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(material);
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), savedAs);
        var top = PixelStart(_output.Camera, new WorldPosition(0, -0.5, 0));
        return new Vector3<int>(pixels[top], pixels[top + 1], pixels[top + 2]);
    }
}
