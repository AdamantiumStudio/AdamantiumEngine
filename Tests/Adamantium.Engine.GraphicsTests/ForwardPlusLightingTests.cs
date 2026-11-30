extern alias engine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Templates.Lights;
using engine::Adamantium.Engine.Tools;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene drawn by the Forward+ pass into an output of its universe, as the editor draws it: the transform
/// service places it for the output's camera, the scene's light manager lights it.</summary>
[TestFixture]
public class ForwardPlusLightingTests
{
    private const uint Size = 256;
    private const int Frames = 4;
    // How far apart two pixels of one flat face may be, in 8-bit levels: the specular term moves a little with the eye.
    private const int EvenWithin = 4;
    // The rows of the ground's far edge, in this view, where it fades out.
    private const int FloorFade = 16;

    private Universe _universe;
    private OffscreenOutput _output;
    private RenderingService _rendering;
    private Texture _texture;

    [SetUp]
    public void MakeUniverse()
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
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(_output);
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        _rendering = rendering;
    }

    [TearDown]
    public void ShutDown()
    {
        _universe.ShutDown();
        _texture?.Dispose();
        GpuFixture.ReleaseRenderDevices();
    }

    // A new scene's sun - turned 150 degrees about X, shining down and towards the camera - on the cube the editor
    // creates, seen from above and in front: each face lit evenly, the top in the sun, the front, turned away from it, by
    // the ambient light alone.
    [Test]
    public void ACubeInTheSun_HasEvenlyLitFaces_TheTopLitAndTheFrontInShade()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -12, -16);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Position = new WorldPosition(0, -7, 8);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        lights.AddLight(sun);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-cube.png");
        var camera = _output.Camera;
        var top = FaceBrightness(pixels, camera, new WorldPosition(0, -0.5, 0), Vector3<double>.UnitX,
            Vector3<double>.UnitZ);
        var front = FaceBrightness(pixels, camera, new WorldPosition(0, 0, -0.5), Vector3<double>.UnitX,
            Vector3<double>.UnitY);

        Assert.Multiple(() =>
        {
            Assert.That(top.Max() - top.Min(), Is.LessThanOrEqualTo(EvenWithin), $"the top is flat: {string.Join(" ", top)}");
            Assert.That(front.Max() - front.Min(), Is.LessThanOrEqualTo(EvenWithin),
                $"the front is flat: {string.Join(" ", front)}");
            Assert.That(top.Average(), Is.GreaterThan(150), "the top, in the sun");
            Assert.That(front.Average(), Is.LessThan(30), "the front, turned away from the sun");
        });
    }

    // A polished metal has no diffuse light: lit physically, its face in the sun but away from the sun's reflection is
    // darker than the same face lit simply, where the color takes the light whatever the metalness.
    [Test]
    public void AMetalCube_LitPhysically_IsDarkerThanLitSimply()
    {
        // From the side, away from where the top mirrors the sun: the sun leans towards -Z, so its reflection does too.
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(16, -12, 0);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        lights.AddLight(sun);

        var simple = TopOf(LightingModel.Simple, "forward-plus-metal-simple.png");
        var physical = TopOf(LightingModel.Physical, "forward-plus-metal-physical.png");

        Assert.Multiple(() =>
        {
            Assert.That(simple, Is.GreaterThan(150), "the top lit simply, in the sun");
            Assert.That(physical, Is.LessThan(simple - 40), "the top lit physically, a metal without its reflection");
        });
    }

    // A cube giving off strong light, seen head on in the dark: in a high dynamic range frame its light spreads past its
    // edges and its face goes to white; drawn straight, nothing shows beside it.
    [TestCase(false)]
    [TestCase(true)]
    public void ABrightCube_GlowsPastItsEdges_OnlyInAHighDynamicRangeFrame(bool highDynamicRange)
    {
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = highDynamicRange;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(8, 4, 2, 0) });
        _universe.EntityWorld.EntityManager.AddEntity(cube, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-glow-{highDynamicRange}.png");
        var camera = _output.Camera;
        var face = PixelStart(camera, new WorldPosition(0, 0, -0.5));
        var beside = PixelStart(camera, new WorldPosition(0.75, 0, -0.5));
        var besideBrightness = (pixels[beside] + pixels[beside + 1] + pixels[beside + 2]) / 3;

        Assert.Multiple(() =>
        {
            Assert.That(pixels[face], Is.GreaterThan(240), "the face's red, its brightest");
            if (highDynamicRange)
            {
                Assert.That(pixels[face + 2], Is.GreaterThan(150), "the face's blue: strong light goes to white");
                Assert.That(besideBrightness, Is.GreaterThan(8), "the glow beside the cube");
            }
            else
            {
                Assert.That(besideBrightness, Is.LessThan(3), "nothing beside the cube");
            }
        });
    }

    // A cube on a floor in the sun, which leans towards -Z: with the sun's shadows on, the floor just past the cube on that
    // side is dark and the floor on the other side lit; without, both are lit alike.
    [TestCase(false)]
    [TestCase(true)]
    public void ACubeOnAFloor_CastsItsShadow_OnlyWhenTheSunHasShadows(bool shadows)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -12, -16);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        sun.GetComponent<Light>().IsWithShadows = shadows;
        lights.AddLight(sun);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        // Up is -Y: the floor's top meets the cube's bottom.
        var floor = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Floor"));
        floor.Transform.Position = new WorldPosition(0, 0.55, 0);
        floor.Transform.ScaleFactor = new Vector3F(8, 0.1f, 8);
        floor.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(floor, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-shadow-{shadows}.png");
        var camera = _output.Camera;
        int BrightnessAt(WorldPosition point)
        {
            var start = PixelStart(camera, point);
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        // The sun 30 degrees off straight down: the shadow of the cube, 1 high, reaches 0.58 past its -Z face.
        var inShadow = BrightnessAt(new WorldPosition(0, 0.5, -0.8));
        var sideways = BrightnessAt(new WorldPosition(1.6, 0.5, -0.8));

        Assert.Multiple(() =>
        {
            Assert.That(sideways, Is.GreaterThan(120), "the floor away from the cube, in the sun");
            if (shadows)
            {
                Assert.That(inShadow, Is.LessThan(sideways / 3), "the floor in the cube's shadow");
            }
            else
            {
                Assert.That(Math.Abs(inShadow - sideways), Is.LessThanOrEqualTo(EvenWithin), "no shadow without shadows");
            }
        });
    }

    // A cube hung 10 above the floor, behind and above a camera looking down at the floor: out of view, its shadow still
    // falls where the camera looks.
    [Test]
    public void ACubeOutOfView_StillCastsItsShadowIntoIt()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -3, -8);
        eye.SetFreeLookAt(new WorldPosition(0, 0.5, -6.3));
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        sun.GetComponent<Light>().IsWithShadows = true;
        lights.AddLight(sun);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.Transform.Position = new WorldPosition(0, -10, 0);
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        var floor = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Floor"));
        floor.Transform.Position = new WorldPosition(0, 0.55, 0);
        floor.Transform.ScaleFactor = new Vector3F(20, 0.1f, 20);
        floor.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(floor, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-shadow-out-of-view.png");
        var camera = _output.Camera;
        int BrightnessAt(WorldPosition point)
        {
            var start = PixelStart(camera, point);
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        // 10 to 11 above the floor, the sun 30 degrees off straight down: the shadow lies 5.3 to 6.9 towards -Z.
        var inShadow = BrightnessAt(new WorldPosition(0, 0.5, -6.1));
        var sideways = BrightnessAt(new WorldPosition(1.6, 0.5, -6.1));

        Assert.Multiple(() =>
        {
            Assert.That(sideways, Is.GreaterThan(120), "the floor beside the shadow, in the sun");
            Assert.That(inShadow, Is.LessThan(sideways / 3), "the floor in the shadow of the cube out of view");
        });
    }

    // A cube masked by its texture casts a shadow only where it is drawn, in view or out of it: none where its texture
    // is below the cutoff all over.
    [TestCase(false, (byte)255)]
    [TestCase(false, (byte)70)]
    [TestCase(true, (byte)255)]
    [TestCase(true, (byte)70)]
    public void AMaskedCube_CastsAShadow_OnlyWhereItsTextureIsDrawn(bool outOfView, byte texelAlpha)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = outOfView ? new WorldPosition(0, -3, -8) : new WorldPosition(0, -12, -16);
        eye.SetFreeLookAt(outOfView ? new WorldPosition(0, 0.5, -6.3) : WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(150));
        sun.GetComponent<Light>().IsWithShadows = true;
        lights.AddLight(sun);
        _texture = RedTexture.Create(_rendering.GraphicsDevice, texelAlpha);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.Transform.Position = outOfView ? new WorldPosition(0, -10, 0) : WorldPosition.Zero;
        cube.AddComponent(new Material { AlphaMode = AlphaMode.Mask, Texture = _texture });
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        var floor = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Floor"));
        floor.Transform.Position = new WorldPosition(0, 0.55, 0);
        floor.Transform.ScaleFactor = new Vector3F(20, 0.1f, 20);
        floor.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(floor, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-masked-shadow-{outOfView}-{texelAlpha}.png");
        var camera = _output.Camera;
        int BrightnessAt(WorldPosition point)
        {
            var start = PixelStart(camera, point);
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        // Where the two cube tests above find the shadow, and the floor beside it.
        var depth = outOfView ? -6.1 : -0.8;
        var inShadow = BrightnessAt(new WorldPosition(0, 0.5, depth));
        var sideways = BrightnessAt(new WorldPosition(1.6, 0.5, depth));

        Assert.Multiple(() =>
        {
            Assert.That(sideways, Is.GreaterThan(120), "the floor beside the shadow, in the sun");
            if (texelAlpha == 255)
            {
                Assert.That(inShadow, Is.LessThan(sideways / 3), "the floor in the shadow of the drawn cube");
            }
            else
            {
                // The floor's highlight moves across it, so only far from the shadow's darkness, not equal.
                Assert.That(inShadow, Is.GreaterThan(sideways * 2 / 3), "no shadow of a cube left out");
            }
        });
    }

    // The furnace: under the same light from every side and no other, a white surface sends back what it gets - neither
    // brighter nor darker than the light - whether it is a rough paint or a metal.
    [TestCase(0f, 1f)]
    [TestCase(1f, 0.5f)]
    public void AWhiteCube_UnderAnEvenSky_SendsBackTheLightItGets(float metal, float rough)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.Sky = SkyKind.Even;
        scene.Environment.SkyStrength = 0.8f;
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material
        {
            Lighting = LightingModel.Physical, DiffuseColor = Vector4F.One, MetallicFactor = metal, RoughnessFactor = rough
        });
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-furnace-{metal}-{rough}.png");
        var start = PixelStart(_output.Camera, new WorldPosition(0, 0, -0.5));
        var face = (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        // The sky's 0.8 as the screen shows it.
        var expected = (int)(255 * (1.055 * Math.Pow(0.8, 1 / 2.4) - 0.055));

        Assert.That(face, Is.InRange(expected - 12, expected + 12), $"the face sends back the sky's {expected}");
    }

    // The sky's cubes face the way the sky does: under a studio sky, light overhead and dark below, a cube's top seen from
    // above and in front is brighter than its front - matt, gathering the light round its normal, or a mirror, the top
    // reflecting the sky and the front the floor.
    [TestCase(0f, 1f)]
    [TestCase(1f, 0f)]
    public void ACubeUnderAStudioSky_HasItsTopBrighterThanItsFront(float metal, float rough)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -4, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.Sky = SkyKind.Studio;
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material
        {
            Lighting = LightingModel.Physical, DiffuseColor = Vector4F.One, MetallicFactor = metal, RoughnessFactor = rough
        });
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-studio-cube-{metal}-{rough}.png");
        int BrightnessAt(WorldPosition position)
        {
            var start = PixelStart(_output.Camera, position);
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        var top = BrightnessAt(new WorldPosition(0, -0.5, 0));
        var front = BrightnessAt(new WorldPosition(0, 0, -0.5));

        Assert.That(top, Is.GreaterThan(front + 30), $"the top {top} under the light above, the front {front}");
    }

    // A scene's environment map is on the device every universe shares textures on: when the universe stops, it goes.
    [Test]
    public void TheEnvironmentMap_GoesWithItsUniverse()
    {
        _universe.EntityWorld.MainScene.Environment.Sky = SkyKind.Studio;
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var main = _rendering.GraphicsDevice.MainDevice;
        int EnvironmentMapsThere()
        {
            var resources = new List<Adamantium.Graphics.Core.GraphicsResource>();
            main.ResourceLoaderDevice.CollectResources(resources);
            return resources.Count(resource => resource.Name == "Environment map");
        }

        var whileDrawn = EnvironmentMapsThere();
        _universe.ShutDown();
        main.DeviceWaitIdle();
        main.ReleaseRetired();

        Assert.Multiple(() =>
        {
            Assert.That(whileDrawn, Is.EqualTo(1), "one for the scene while it is drawn");
            Assert.That(EnvironmentMapsThere(), Is.Zero, "none once the universe stopped");
        });
    }

    // One sky for the scene: a second view of it, its frame on a queue of its own, lights the cube by the cubes the first
    // view made - its top under the light above brighter than its front, as in the first.
    [Test]
    public void TwoViewsOfAScene_LightItByTheOneSky()
    {
        var second = new OffscreenOutput(Size, Size);
        _universe.AddOutput(second);
        RunFrame();
        var secondRendering = _universe.CreateRenderService<RenderingService>(second);
        secondRendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        foreach (var output in new[] { _output, second })
        {
            output.Camera.Owner.Transform.Position = new WorldPosition(0, -4, -4);
            output.Camera.SetFreeLookAt(WorldPosition.Zero);
        }

        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.Sky = SkyKind.Studio;
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { Lighting = LightingModel.Physical, DiffuseColor = Vector4F.One });
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            second.Camera.Update(default);
            RunFrame();
        }

        (int Top, int Front) Faces(OffscreenOutput output, string savedAs)
        {
            var pixels = Pixels(output.ReadFrame(), savedAs);
            int BrightnessAt(WorldPosition position)
            {
                var start = PixelStart(output.Camera, position);
                return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
            }

            return (BrightnessAt(new WorldPosition(0, -0.5, 0)), BrightnessAt(new WorldPosition(0, 0, -0.5)));
        }

        var first = Faces(_output, "forward-plus-one-sky-first.png");
        var other = Faces(second, "forward-plus-one-sky-second.png");

        Assert.Multiple(() =>
        {
            Assert.That(secondRendering.GraphicsDevice, Is.Not.SameAs(_rendering.GraphicsDevice), "a device each");
            Assert.That(first.Top, Is.GreaterThan(first.Front + 30), $"the first view: {first}");
            Assert.That(other, Is.EqualTo(first), "the second view, lit alike");
        });
    }

    // A normal map bends the normal the way glTF draws it, its red along the picture's right and its green up it: a quad
    // facing the camera, lit from above and in front, its map leaning every normal up the screen, is brighter than the
    // same quad flat - its picture upright and the map's green leaning, or its picture turned a quarter so its right
    // runs up and the map's red leaning; whether the mesh has tangents or its frame is found in the pixel, on a mirrored
    // copy, and on the back of a two-sided quad.
    [TestCase(true, false, false, false)]
    [TestCase(false, false, false, false)]
    [TestCase(true, true, false, false)]
    [TestCase(false, true, false, false)]
    [TestCase(true, false, true, false)]
    [TestCase(false, false, true, false)]
    [TestCase(true, false, false, true)]
    [TestCase(false, false, false, true)]
    public void ANormalMapLeaningUp_TurnsTheQuadToALightAbove(bool withTangents, bool mirrored, bool turned, bool behind)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, behind ? 4 : -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        // Towards the sun: up and towards the camera, at 45 degrees to the quad.
        sun.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(behind ? 135 : -135));
        lights.AddLight(sun);
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        // Every normal leant halfway up the picture, (0, 0.71, 0.71), or along its right, (0.71, 0, 0.71).
        using var leaning = turned ? SolidPng(4, 218, 128, 218) : SolidPng(4, 128, 218, 218);
        using var map = Adamantium.Graphics.Texture.LoadWithMipmaps(device, leaning, srgb: false);

        int QuadBrightness(Texture normals, string savedAs)
        {
            var quad = new Entity(null, "Quad");
            quad.AddComponent(new MeshData { Mesh = QuadFacingTheCamera(withTangents, turned) });
            quad.AddComponent(new Material
            {
                Lighting = LightingModel.Physical, DiffuseColor = Vector4F.One, RoughnessFactor = 1,
                NormalTexture = normals, Faces = MaterialFaces.Both
            });
            if (mirrored)
            {
                quad.Transform.ScaleFactor = new Vector3F(-1, 1, 1);
            }

            _universe.EntityWorld.EntityManager.AddEntity(quad, scene);
            for (var frame = 0; frame < Frames; frame++)
            {
                RunFrame();
            }

            var pixels = Pixels(_output.ReadFrame(), savedAs);
            var start = PixelStart(_output.Camera, WorldPosition.Zero);
            _universe.EntityWorld.EntityManager.RemoveEntity(quad);
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        var flat = QuadBrightness(null, $"forward-plus-quad-flat-{withTangents}-{mirrored}-{turned}-{behind}.png");
        var bent = QuadBrightness(map, $"forward-plus-quad-bent-{withTangents}-{mirrored}-{turned}-{behind}.png");

        Assert.That(bent, Is.GreaterThan(flat + 15), $"turned to the light: {bent}, flat {flat}");
    }

    // A studio sky behind a scene with nothing in it: light overhead, darker below - whichever way the camera turns, its
    // far plane as far as an editor's.
    [TestCase(0.0, 1000f)]
    [TestCase(0.0, 1e9f)]
    [TestCase(37.0, 1e9f)]
    [TestCase(133.0, 1e9f)]
    [TestCase(251.0, 1e9f)]
    public void AStudioSky_IsDrawnBehindTheScene_LightAboveAndDarkBelow(double yawDegrees, float far)
    {
        var eye = _output.Camera;
        eye.ZFar = far;
        eye.Owner.Transform.Position = WorldPosition.Zero;
        var yaw = double.DegreesToRadians(yawDegrees);
        eye.SetFreeLookAt(new WorldPosition(10 * Math.Sin(yaw), 0, 10 * Math.Cos(yaw)));
        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.Sky = SkyKind.Studio;
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-studio-sky-{yawDegrees}-{far}.png");
        int BrightnessAt(int x, int y)
        {
            var start = (y * (int)Size + x) * 4;
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        var top = BrightnessAt((int)Size / 2, 2);
        var bottom = BrightnessAt((int)Size / 2, (int)Size - 3);

        Assert.Multiple(() =>
        {
            Assert.That(top, Is.GreaterThan(150), "the sky above");
            Assert.That(bottom, Is.LessThan(top - 40), "the floor below, darker");
        });
    }

    // The grid knows the frame it is drawn into by the frame itself: in a high dynamic range frame its colors are decoded
    // for the linear light, and its floor comes to the screen as in a plain frame, not washed out by the curve.
    [Test]
    public void TheGroundGrid_InAHighDynamicRangeFrame_LooksAsInAPlainOne()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -2, 0);
        eye.SetFreeLookAt(new WorldPosition(0, -1.6, 10));
        var scene = _universe.EntityWorld.MainScene;
        _universe.Satellites.Add(new engine::Adamantium.Engine.Observatory(_universe, _universe.EntityWorld));
        var tools = _universe.EntityWorld.CreateService<ToolsService>(_universe.EntityWorld);
        tools.AttachProcessor(new GroundGrid());
        _rendering.AttachProcessor(new ToolsOverlayProcessor(tools));
        int FloorBrightness(bool highDynamicRange)
        {
            scene.Environment.HighDynamicRange = highDynamicRange;
            for (var frame = 0; frame < Frames; frame++)
            {
                RunFrame();
            }

            var pixels = Pixels(_output.ReadFrame(), $"forward-plus-grid-floor-{highDynamicRange}.png");
            // Low in the picture, between the lines: the floor alone.
            var start = ((int)Size - 6) * (int)Size * 4 + 8 * 4;
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        var plain = FloorBrightness(false);
        var highRange = FloorBrightness(true);

        Assert.That(highRange, Is.InRange(plain - 12, plain + 12), $"the floor: {highRange}, in a plain frame {plain}");
    }

    // The editor's ground grid lies over the sky: below the horizon its floor all along, no speck of the sky through it
    // where the floor runs past the far plane - in a high dynamic range frame as in a plain one.
    [TestCase(false)]
    [TestCase(true)]
    public void TheGroundGrid_LiesOverTheSky_WithNoSpeckAtTheHorizon(bool highDynamicRange)
    {
        var eye = _output.Camera;
        // So near that the far floor's depth, pushed back a little, comes to the far end itself - where nothing was drawn.
        eye.ZNear = 0.0005f;
        eye.Owner.Transform.Position = new WorldPosition(0, -2, 0);
        eye.SetFreeLookAt(new WorldPosition(0, -1.6, 10));
        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.HighDynamicRange = highDynamicRange;
        _universe.Satellites.Add(new engine::Adamantium.Engine.Observatory(_universe, _universe.EntityWorld));
        var tools = _universe.EntityWorld.CreateService<ToolsService>(_universe.EntityWorld);
        tools.AttachProcessor(new GroundGrid());
        _rendering.AttachProcessor(new ToolsOverlayProcessor(tools));
        byte[] Frame(SkyKind sky)
        {
            scene.Environment.Sky = sky;
            for (var frame = 0; frame < Frames; frame++)
            {
                RunFrame();
            }

            return Pixels(_output.ReadFrame(), $"forward-plus-sky-under-grid-{sky}-{highDynamicRange}.png");
        }

        var bare = Frame(SkyKind.None);
        var starry = Frame(SkyKind.Stars);
        // Wherever the floor shows without a sky, it shows the same with one - but along its far edge, where it fades out
        // and what is behind shows through it, as it should.
        bool IsFloor(int pixel) => bare[pixel] + bare[pixel + 1] + bare[pixel + 2] >= 30;
        var farEdge = 0;
        while (farEdge < (int)Size && !IsFloor((farEdge * (int)Size + (int)Size / 2) * 4))
        {
            farEdge++;
        }

        var floorPixels = 0;
        var differing = 0;
        for (var pixel = (farEdge + FloorFade) * (int)Size * 4; pixel < bare.Length; pixel += 4)
        {
            if (!IsFloor(pixel))
            {
                continue;
            }

            floorPixels++;
            if (Math.Abs(bare[pixel] - starry[pixel]) > 6 || Math.Abs(bare[pixel + 2] - starry[pixel + 2]) > 6)
            {
                differing++;
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(floorPixels, Is.GreaterThan(Size * Size / 8), "the floor fills the lower part");
            Assert.That(differing, Is.EqualTo(0), $"floor pixels the sky shows through, of {floorPixels}");
        });
    }

    // A cube painted in a checker of single texels, seen far enough that a dozen texels fall in a pixel, lit head on:
    // with its mip levels its face is an even grey; without, each pixel picks what texels it happens to hit.
    [Test]
    public void AFineCheckerSeenFarOff_IsAnEvenGrey_OnlyWithMipmaps()
    {
        var (withLevels, withSpread) = CheckerFace(withMipmaps: true);
        var (withoutLevels, withoutSpread) = CheckerFace(withMipmaps: false);

        Assert.Multiple(() =>
        {
            Assert.That((withLevels, withoutLevels), Is.EqualTo((9u, 1u)), "levels down to one texel, or none");
            Assert.That(withSpread, Is.LessThanOrEqualTo(12), "an even grey with the levels");
            Assert.That(withoutSpread, Is.GreaterThan(withSpread * 3), "shimmering without them");
        });
    }

    // A picture of colors is read through an sRGB format - decoded before it is filtered and halved into its levels, in
    // linear light - and one of data as it is.
    [Test]
    public void AColorPicture_IsReadThroughAnSrgbFormat_AndADataOneAsItIs()
    {
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        using var colorPicture = CheckerPng(16);
        using var dataPicture = CheckerPng(16);
        using var colors = Adamantium.Graphics.Texture.LoadWithMipmaps(device, colorPicture, srgb: true);
        using var data = Adamantium.Graphics.Texture.LoadWithMipmaps(device, dataPicture, srgb: false);

        Assert.Multiple(() =>
        {
            Assert.That(colors.Description.Format, Is.EqualTo(Adamantium.Vulkan.Core.Format.R8G8B8A8_SRGB));
            Assert.That(data.Description.Format, Is.EqualTo(Adamantium.Vulkan.Core.Format.R8G8B8A8_UNORM));
            Assert.That(colors.Description.MipLevels, Is.EqualTo(5u), "an sRGB format is halved too");
        });
    }

    // A picture of colors of 16 bits a channel has no sRGB format to be read through: its colors are decoded into linear
    // light as they are copied, its alpha kept; one of data is copied as it is.
    [TestCase(true, 14027)]
    [TestCase(false, 32768)]
    public void ASixteenBitPicture_OfColors_IsDecodedAsItIsCopied(bool srgb, int expected)
    {
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        using var image = Image.New2D(4, 4, SurfaceFormat.R16G16B16A16.UNorm);
        var values = new ushort[4 * 4 * 4];
        Array.Fill(values, (ushort)32768);
        System.Runtime.InteropServices.Marshal.Copy(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()).ToArray(), 0,
            image.GetPixelBuffer(0, 0).DataPointer, values.Length * 2);
        using var png = new MemoryStream();
        image.Save(png, ImageFileType.Png);
        png.Position = 0;
        using var texture = Adamantium.Graphics.Texture.LoadWithMipmaps(device, png, srgb);
        using var back = texture.ToImage();
        var pixels = back.GetPixelBuffer(0, 0).GetPixels<ushort>();

        Assert.Multiple(() =>
        {
            Assert.That(texture.Description.Format, Is.EqualTo(Adamantium.Vulkan.Core.Format.R16G16B16A16_UNORM));
            Assert.That((int)pixels[0], Is.InRange(expected - 20, expected + 20), "the red");
            Assert.That((int)pixels[3], Is.EqualTo(32768), "the alpha, as it is");
        });
    }

    // A bright bar a pixel wide moved across the pixels a quarter at a time: its samples fall two in one pixel and two in
    // the next, or all in one, and the row it lies in holds the same - each pixel its share of the bar's white, as a plain
    // frame's samples average, not the bar's light shared out and then brightened, which makes a split bar twice as
    // bright. Over nothing, and over a dark wall that covers the rest of each pixel.
    [TestCase(false)]
    [TestCase(true)]
    public void ABrightBarAPixelWide_GivesTheSameLight_WhereverItFallsInThePixel(bool overADarkWall)
    {
        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.HighDynamicRange = true;
        scene.Environment.Glow = 0;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        RunFrame();
        if (overADarkWall)
        {
            var wall = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Wall"));
            wall.AddComponent(new Material { DiffuseColor = new Vector4F(0.02f, 0.02f, 0.02f, 1) });
            wall.Transform.ScaleFactor = new Vector3F(8, 8, 0.1f);
            wall.Transform.Position = new WorldPosition(0, 0, 1);
            _universe.EntityWorld.EntityManager.AddEntity(wall, scene);
        }

        var unitsAPixel = 1.0 / (Clip(eye, new WorldPosition(1, 0, 0)) - Clip(eye, WorldPosition.Zero)) / (Size / 2.0);
        var bar = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Bar"));
        bar.AddComponent(new Material { DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(16, 16, 16, 0) });
        bar.Transform.ScaleFactor = new Vector3F((float)unitsAPixel, 1, 0.1f);
        _universe.EntityWorld.EntityManager.AddEntity(bar, scene);
        var rows = new List<int>();
        for (var step = 0; step < 4; step++)
        {
            bar.Transform.Position = new WorldPosition(unitsAPixel * (0.5 + step * 0.25), 0, 0);
            for (var frame = 0; frame < Frames; frame++)
            {
                RunFrame();
            }

            var pixels = Pixels(_output.ReadFrame(), $"forward-plus-bar-{overADarkWall}-{step}.png");
            var middle = (int)Size / 2;
            var row = 0;
            for (var column = middle - 4; column <= middle + 4; column++)
            {
                row += pixels[(middle * (int)Size + column) * 4 + 1];
            }

            rows.Add(row);
        }

        Assert.That(rows.Max() - rows.Min(), Is.LessThanOrEqualTo(8), $"the row at each quarter: {string.Join(" ", rows)}");
    }

    // Where a point of the world falls across the picture, from -1 at its left to 1 at its right.
    private static double Clip(Camera camera, WorldPosition point)
    {
        return Vector3F.TransformCoordinate(point.OffsetFrom(camera.WorldPosition), camera.ViewProjectionMatrix).X;
    }

    // The checker cube's texture's levels, and how far apart the brightness of points on its face lie.
    private (uint Levels, int Spread) CheckerFace(bool withMipmaps)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -12);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        if (!scene.Satellites.TryGet<LightManager>(out _))
        {
            var lights = new LightManager(_universe, scene);
            scene.Satellites.Add(lights);
            var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
            sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(-90));
            lights.AddLight(sun);
        }

        using var picture = CheckerPng(256);
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        using var texture = withMipmaps
            ? Adamantium.Graphics.Texture.LoadWithMipmaps(device, picture, srgb: true)
            : Adamantium.Graphics.Texture.Load(device, picture);
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { DiffuseColor = Vector4F.One, Texture = texture });
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var face = FaceBrightness(Pixels(_output.ReadFrame(), $"forward-plus-checker-{withMipmaps}.png"), _output.Camera,
            new WorldPosition(0, 0, -0.5), Vector3<double>.UnitX, Vector3<double>.UnitY);
        _universe.EntityWorld.EntityManager.RemoveEntity(cube);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        return (texture.Description.MipLevels, face.Max() - face.Min());
    }

    // A quad two wide facing the camera at -Z, its corners from the top left (up is -Y) round to the right. Its picture
    // upright - v counting from the top - or turned a quarter to the left, its right running up.
    private static Mesh QuadFacingTheCamera(bool withTangents, bool turned)
    {
        var mesh = new Mesh(Adamantium.Graphics.Core.PrimitiveType.TriangleList);
        mesh.SetPoints([
            new Vector3<double>(-1, -1, 0), new Vector3<double>(1, -1, 0), new Vector3<double>(1, 1, 0),
            new Vector3<double>(-1, 1, 0)
        ]);
        mesh.SetIndices([0, 1, 2, 0, 2, 3]);
        mesh.SetNormals([-Vector3F.UnitZ, -Vector3F.UnitZ, -Vector3F.UnitZ, -Vector3F.UnitZ]);
        mesh.SetUVs(0, turned
            ? [new Vector2F(1, 0), new Vector2F(1, 1), new Vector2F(0, 1), new Vector2F(0, 0)]
            : [new Vector2F(0, 0), new Vector2F(1, 0), new Vector2F(1, 1), new Vector2F(0, 1)]);
        return withTangents ? mesh.CalculateTangentsAndBinormals() : mesh;
    }

    // A PNG of one color.
    private static MemoryStream SolidPng(int side, byte red, byte green, byte blue)
    {
        using var image = Image.New2D((uint)side, (uint)side, SurfaceFormat.R8G8B8A8.UNorm);
        var texels = new byte[side * side * 4];
        for (var at = 0; at < texels.Length; at += 4)
        {
            texels[at] = red;
            texels[at + 1] = green;
            texels[at + 2] = blue;
            texels[at + 3] = 255;
        }

        System.Runtime.InteropServices.Marshal.Copy(texels, 0, image.GetPixelBuffer(0, 0).DataPointer, texels.Length);
        var stream = new MemoryStream();
        image.Save(stream, ImageFileType.Png);
        stream.Position = 0;
        return stream;
    }

    // A PNG of black and white texels in turn.
    private static MemoryStream CheckerPng(int side)
    {
        using var image = Image.New2D((uint)side, (uint)side, SurfaceFormat.R8G8B8A8.UNorm);
        var texels = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var value = (byte)((x + y) % 2 == 0 ? 255 : 0);
                var at = (y * side + x) * 4;
                texels[at] = texels[at + 1] = texels[at + 2] = value;
                texels[at + 3] = 255;
            }
        }

        System.Runtime.InteropServices.Marshal.Copy(texels, 0, image.GetPixelBuffer(0, 0).DataPointer, texels.Length);
        var stream = new MemoryStream();
        image.Save(stream, ImageFileType.Png);
        stream.Position = 0;
        return stream;
    }

    // How bright the top of a metal cube in the sun is, lit by the given model.
    private double TopOf(LightingModel lighting, string savedAs)
    {
        var scene = _universe.EntityWorld.MainScene;
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Cube"));
        cube.AddComponent(new Material { Lighting = lighting, MetallicFactor = 1, RoughnessFactor = 0.3f });
        _universe.EntityWorld.EntityManager.AddEntity(cube, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var top = FaceBrightness(Pixels(_output.ReadFrame(), savedAs), _output.Camera, new WorldPosition(0, -0.5, 0),
            Vector3<double>.UnitX, Vector3<double>.UnitZ);
        _universe.EntityWorld.EntityManager.RemoveEntity(cube);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        return top.Average();
    }

    // The brightness of a 4 x 4 grid of points inside a face of the unit cube.
    private static List<int> FaceBrightness(byte[] pixels, Camera camera, WorldPosition center,
        Vector3<double> across, Vector3<double> along)
    {
        var brightness = new List<int>();
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                var point = center + across * (column * 0.2 - 0.3) + along * (row * 0.2 - 0.3);
                var start = PixelStart(camera, point);
                brightness.Add((pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3);
            }
        }

        return brightness;
    }

    // Where the pixel a point of the world is drawn on starts in the picture's bytes.
    private static int PixelStart(Camera camera, WorldPosition point)
    {
        var relative = point.OffsetFrom(camera.WorldPosition);
        var clip = Vector3F.TransformCoordinate(relative, camera.ViewProjectionMatrix);
        var x = Math.Clamp((int)((clip.X * 0.5f + 0.5f) * Size), 0, (int)Size - 1);
        var y = Math.Clamp((int)((clip.Y * 0.5f + 0.5f) * Size), 0, (int)Size - 1);
        return (y * (int)Size + x) * 4;
    }

    // The input service updates the editor's cameras; this universe has none.
    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }

    private static byte[] Pixels(Image picture, string savedAs)
    {
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }
}
