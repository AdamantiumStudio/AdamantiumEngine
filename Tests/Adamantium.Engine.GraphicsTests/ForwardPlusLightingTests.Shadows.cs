extern alias engine;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

// The shadows a directional light casts by maps, in each quality there is.
public partial class ForwardPlusLightingTests
{
    // Enough for the squares that are not drawn in every frame.
    private const int ShadowFrames = 12;

    // The sun right above a cube over a floor: the floor under it is in its shadow, beside it is not.
    [TestCase(ShadowQuality.Off, false)]
    [TestCase(ShadowQuality.Low, true)]
    [TestCase(ShadowQuality.Medium, true)]
    [TestCase(ShadowQuality.High, true)]
    [TestCase(ShadowQuality.Highest, true)]
    public void ACubeOverAFloor_CastsAShadow_InEachQualityButOff(ShadowQuality quality, bool castsShadow)
    {
        var scene = _universe.EntityWorld.MainScene;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -6, -10);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.GetComponent<Light>().IsWithShadows = true;
        sun.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(180)).As<double>();
        lights.AddLight(sun);
        AddShape(scene, "Cube", WorldPosition.Zero, Vector3F.One);
        AddShape(scene, "Floor", new WorldPosition(0, 2, 0), new Vector3F(20, 0.1f, 20));
        _processor.ShadowQuality = quality;

        for (var frame = 0; frame < ShadowFrames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"shadow-{quality}.png");
        var under = pixels[PixelStart(eye, new WorldPosition(0, 1.95, 0)) + 1];
        var beside = pixels[PixelStart(eye, new WorldPosition(3, 1.95, 0)) + 1];

        Assert.That(beside - under, castsShadow ? Is.GreaterThan(40) : Is.LessThan(10),
            $"under {under}, beside {beside}");
    }

    private void AddShape(Scene scene, string name, WorldPosition position, Vector3F scale)
    {
        var shape = new ShapeTemplate(new CubeShape()).Build(new Entity(null, name));
        shape.AddComponent(new Material());
        shape.Transform.Position = position;
        shape.Transform.ScaleFactor = scale;
        _universe.EntityWorld.EntityManager.AddEntity(shape, scene);
    }
}
