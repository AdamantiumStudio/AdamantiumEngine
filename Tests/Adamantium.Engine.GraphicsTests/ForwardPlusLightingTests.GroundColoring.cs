extern alias engine;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A quad of ground colored pixel by pixel - red grass, green rock, blue snow - its height its normal map's alpha, a
    // metre at most, its ground reaching a metre: grass low and level, snow high, rock where it stands upright - a flat
    // ground's up being -Y, a round one's away from its ball's centre, here a long way behind the quad.
    [TestCase((byte)0, true, 0)]
    [TestCase((byte)255, true, 2)]
    [TestCase((byte)0, false, 1)]
    public void AGroundColoredPixelByPixel_TakesItsColorFromItsHeightAndSlope(byte height, bool round, int strongest)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        sun.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(-135));
        lights.AddLight(sun);
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        // The quad's own normal, -Z, toward the eye.
        using var facing = SolidPng(4, 128, 128, 0, height);
        using var normals = Adamantium.Graphics.Texture.Load(device, facing, LinearPicture);
        var coloring = new GroundColoring
        {
            Grass = new Vector3F(1, 0, 0), Earth = new Vector3F(1, 0, 0), Rock = new Vector3F(0, 1, 0),
            Snow = new Vector3F(0, 0, 1), Sand = new Vector3F(1, 0, 0), Reach = 1, Earthen = new Vector2F(2, 3),
            Snowy = new Vector2F(0.4f, 0.6f), Rocky = new Vector2F(0.5f, 0.7f), SnowSlides = new Vector2F(2, 3),
            Sandy = new Vector2F(1, 3)
        };

        var quad = new Entity(null, "Ground");
        quad.AddComponent(new MeshData { Mesh = QuadFacingTheCamera(false, false) });
        quad.AddComponent(new Material
        {
            Lighting = LightingModel.PBR, DiffuseColor = Vector4F.One, RoughnessFactor = 1, Faces = MaterialFaces.Both,
            NormalTexture = normals, IsNormalMapInObjectSpace = true, GroundColoring = coloring,
            GroundCenter = round ? new Vector3F(0, 0, 1000) : null
        });
        _universe.EntityWorld.EntityManager.AddEntity(quad, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-ground-{height}-{round}.png");
        var start = PixelStart(_output.Camera, WorldPosition.Zero);
        _universe.EntityWorld.EntityManager.RemoveEntity(quad);
        int[] channels = [pixels[start], pixels[start + 1], pixels[start + 2]];

        for (var channel = 0; channel < 3; channel++)
        {
            if (channel != strongest)
                Assert.That(channels[strongest], Is.GreaterThan(channels[channel] + 30),
                    $"red, green, blue: {string.Join(" ", channels)}");
        }
    }
}
