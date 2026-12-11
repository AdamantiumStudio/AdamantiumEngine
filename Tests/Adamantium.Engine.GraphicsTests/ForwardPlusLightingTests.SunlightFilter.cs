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
    // A filter letting a sun's red through and little of its green and blue: the cube's top in the
    // sun is lit red; the sun itself, a white light, is not changed.
    [Test]
    public void ASunThroughAFilter_LightsTheSceneInTheColorLetThrough()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -12, -16);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        lights.AddLight(sun);
        var filter = _universe.EntityWorld.CreateService<RedSunlightService>(_universe.EntityWorld);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-filtered-sun.png");
        var top = PixelStart(_output.Camera, new WorldPosition(0, -0.5, 0));

        Assert.Multiple(() =>
        {
            Assert.That(filter.Asked, Is.GreaterThan(0), "the filter is asked for the sun");
            Assert.That(pixels[top], Is.GreaterThan(150), "the top's red, let through");
            Assert.That(pixels[top + 1], Is.LessThan(pixels[top] / 2), "the top's green, mostly held back");
            Assert.That(pixels[top + 2], Is.LessThan(pixels[top] / 2), "the top's blue, mostly held back");
            Assert.That(sun.GetComponent<Light>().Color, Is.EqualTo(Vector3F.One), "the sun's own colour");
        });
    }
}
