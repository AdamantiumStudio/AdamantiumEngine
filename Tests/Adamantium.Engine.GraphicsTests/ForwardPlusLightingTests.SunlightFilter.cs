extern alias engine;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A world's air letting a sun's red through and little of its green and blue, as low in the sky: the cube's top in the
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

    // Air as clear as none, what hangs in it shading its first half: a cube's top, half of it under that, is dark there
    // and lit where it is not.
    [Test]
    public void WhatHangsInTheAir_ShadesWhatIsUnderIt()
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
        _universe.EntityWorld.CreateService<HalfShadedService>(_universe.EntityWorld);
        var cube = new ShapeTemplate(new CubeShape { Size = new Vector3<double>(8, 1, 1) })
            .Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-shaded-sun.png");
        var shaded = PixelStart(_output.Camera, new WorldPosition(-2, -0.5, 0));
        var lit = PixelStart(_output.Camera, new WorldPosition(2, -0.5, 0));

        Assert.That(pixels[shaded], Is.LessThan(pixels[lit] / 2), $"{pixels[shaded]} shaded, {pixels[lit]} lit");
    }

    /// <summary>A world's clear air, a thousand kilometres through, its ground far under the world's middle; what hangs in
    /// it lets no light through to where X is under nought.</summary>
    private sealed class HalfShadedService(EntityWorld world) : EntityService(world), ISunlightFilter
    {
        private const double Radius = 1000;
        private const int Side = 4;

        public override bool IsUpdateService => true;

        public override bool IsRenderingService => false;

        public override EntityServiceType ServiceType => EntityServiceType.Update;

        public Sunlight Reaching(Scene scene, Camera camera, Light light, Sunlight sunlight) => sunlight;

        public void CollectAirs(IGraphicsDevice device, Scene scene, Camera camera,
            System.Collections.Generic.List<SunlightAir> airs)
        {
            // Four halves of one a texel: all the light through, and none of the way through haze to mind.
            var clear = new uint[SunlightAir.TableWidth * SunlightAir.TableHeight * 2];
            System.Array.Fill(clear, 0x3C003C00u);
            var shade = new float[Side * Side];
            for (var texel = 0; texel < shade.Length; texel++)
            {
                shade[texel] = texel % Side < Side / 2 ? 0 : 1;
            }

            // Down in the world is +Y.
            var centre = (new WorldPosition(0, Radius, 0) - camera.WorldPosition).As<float>();
            var across = Vector3F.TransformNormal(new Vector3F(0.05f, 0, 0), camera.ViewMatrix);
            var down = Vector3F.TransformNormal(new Vector3F(0, 0, 0.05f), camera.ViewMatrix);
            var eye = camera.WorldPosition;
            airs.Add(new SunlightAir
            {
                Centre = Vector3F.TransformNormal(centre, camera.ViewMatrix),
                UnitLength = 1,
                Bottom = (float)Radius,
                Top = (float)Radius + 200,
                Transmittance = device.UploadFrameData<uint>(clear),
                Shade = device.UploadFrameData<float>(shade),
                ShadeSide = Side,
                ShadeAcross = new Vector4F(across, (float)(0.5 + eye.X * 0.05)),
                ShadeDown = new Vector4F(down, (float)(0.5 + eye.Z * 0.05)),
                ShadeBottom = 50,
                ShadeTop = 100
            });
        }
    }

    /// <summary>A world's air that lets all of a sun's red through and a fifth of its green and blue.</summary>
    private sealed class RedSunlightService(EntityWorld world) : EntityService(world), ISunlightFilter
    {
        public int Asked { get; private set; }

        public override bool IsUpdateService => true;

        public override bool IsRenderingService => false;

        public override EntityServiceType ServiceType => EntityServiceType.Update;

        public Sunlight Reaching(Scene scene, Camera camera, Light light, Sunlight sunlight)
        {
            Asked++;
            return sunlight with { Color = sunlight.Color * new Vector3F(1, 0.2f, 0.2f) };
        }

        public void CollectAirs(IGraphicsDevice device, Scene scene, Camera camera,
            System.Collections.Generic.List<SunlightAir> airs)
        {
        }
    }
}
