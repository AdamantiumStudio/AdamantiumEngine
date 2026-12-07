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
    // A quad four away in the sun under a layer that halves its brightness: darker where the weights map lays the layer,
    // as it is where the map lays none, where it has no map, or past the layers' fade distance.
    [TestCase(255, true, 100f, true)]
    [TestCase(0, true, 100f, false)]
    [TestCase(255, false, 100f, false)]
    [TestCase(255, true, 2f, false)]
    public void ALayerHalvingTheBrightness_DarkensTheQuad_WhereItIsLaidAndSeen(int share, bool withWeights, float fade,
        bool darker)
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
        // The normal unbent, the roughness as it is, the brightness halved.
        using var halving = SolidPng(4, 128, 128, 128, 64);
        using var tile = Adamantium.Graphics.Texture.Load(device, halving, LinearPicture);
        using var shares = SolidPng(4, (byte)share, 0, 0, 0);
        using var weights = Adamantium.Graphics.Texture.Load(device, shares, LinearPicture);
        var layers = new SurfaceLayers([tile], 1f, fade);

        int QuadBrightness(bool layered, string savedAs)
        {
            var quad = new Entity(null, "Quad");
            quad.AddComponent(new MeshData { Mesh = QuadFacingTheCamera(true, false) });
            quad.AddComponent(new Material
            {
                Lighting = LightingModel.PBR, DiffuseColor = Vector4F.One, RoughnessFactor = 1, Faces = MaterialFaces.Both,
                Layers = layered ? layers : null, LayerWeights = layered && withWeights ? weights : null
            });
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

        var plain = QuadBrightness(false, $"forward-plus-layers-plain-{share}-{withWeights}-{fade}.png");
        var layered = QuadBrightness(true, $"forward-plus-layers-laid-{share}-{withWeights}-{fade}.png");

        if (darker)
            Assert.That(layered, Is.LessThan(plain - 15), $"layered: {layered}, plain {plain}");
        else
            Assert.That(layered, Is.EqualTo(plain).Within(EvenWithin), $"layered: {layered}, plain {plain}");
    }
}
