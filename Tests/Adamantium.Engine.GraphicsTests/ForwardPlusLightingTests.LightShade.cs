extern alias engine;
using System;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Rendering;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // Under fog and no clouds: no texels, and a share of the light lost under the top alone.
    [TestCase(2f, 0.95f, false)]
    [TestCase(2f, 0f, true)]
    [TestCase(-2f, 0.95f, true)]
    public void AShadeOfNoTexels_DimsWhatIsUnderItsTop(float top, float dimmed, bool isLit)
    {
        var lit = BrightnessUnder(() => new LightShade
        {
            Side = 1,
            Past = 1,
            Across = new Vector4F(0, 0, 0, 3),
            Bottom = top - 1,
            Top = top,
            Dimmed = dimmed
        }, $"dimmed-{top}-{dimmed}");

        Assert.That(lit, isLit ? Is.GreaterThan(150) : Is.LessThan(60));
    }

    // A shade that lets nothing through where it reaches: the sunlit top is dark under it, lit over it, and where it
    // does not reach as light as it says it is past it.
    [TestCase(0.5f, 0f, 1f, false)]
    [TestCase(0.5f, 9f, 0f, true)]
    [TestCase(3f, 0f, 1f, true)]
    [TestCase(3f, 0f, 0f, false)]
    public void AShadeInTheSunsWay_DarkensWhatIsUnderIt(float across, float height, float past, bool isLit)
    {
        const uint side = 4;
        const float bottom = 1;
        const float top = 2;
        LightShade Shade() => new()
        {
            Texels = _rendering.GraphicsDevice.UploadFrameData<float>(new float[side * side]),
            Side = side,
            Past = past,
            Across = new Vector4F(0, 0, 0, across),
            Down = new Vector4F(0, 0, 0, 0.5f),
            Height = new Vector4F(0, 0, 0, height),
            Bottom = bottom,
            Top = top
        };

        var lit = BrightnessUnder(Shade, $"{across}-{height}-{past}");

        Assert.That(lit, isLit ? Is.GreaterThan(150) : Is.LessThan(30));
    }

    // How bright a sunlit cube's top is under the shade.
    private double BrightnessUnder(Func<LightShade> shade, string name)
    {
        _rendering.DetachProcessor(_processor);
        _processor = new ShadedSunSceneProcessor(shade);
        _rendering.AttachProcessor(_processor);
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -12, -16);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150)).As<double>();
        lights.AddLight(sun);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-shade-{name}.png");
        return FaceBrightness(pixels, _output.Camera, new WorldPosition(0, -0.5, 0), Vector3<double>.UnitX,
            Vector3<double>.UnitZ).Average();
    }
}
