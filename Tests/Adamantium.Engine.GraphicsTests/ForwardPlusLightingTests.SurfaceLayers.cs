extern alias engine;
using System;
using System.IO;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A quad four away in the sun under a layer that halves its brightness: darker where the weights map lays the layer,
    // as it is where the map lays none or where it has no map - and darker still with its tiles so small that a pixel
    // spans thousands of them: the layers never fade out.
    [TestCase(255, true, 1f, true)]
    [TestCase(0, true, 1f, false)]
    [TestCase(255, false, 1f, false)]
    [TestCase(255, true, 1e-3f, true)]
    public void ALayerHalvingTheBrightness_DarkensTheQuad_WhereItIsLaid(int share, bool withWeights, float tileSize,
        bool darker)
    {
        LightTheQuadFromAbove();
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        // The normal unbent, the roughness as it is, the brightness halved.
        using var halving = SolidPng(4, 128, 128, 128, 64);
        using var tile = Adamantium.Graphics.Texture.Load(device, halving, LinearPicture);
        using var shares = SolidPng(4, (byte)share, 0, 0, 0);
        using var weights = Adamantium.Graphics.Texture.Load(device, shares, LinearPicture);
        var layers = new SurfaceLayers([tile], tileSize);

        int Brightness(bool layered, string savedAs)
        {
            var pixels = LayeredQuadPixels(QuadFacingTheCamera(true, false), WorldPosition.Zero,
                layered ? layers : null, layered && withWeights ? weights : null, savedAs);
            var start = PixelStart(_output.Camera, WorldPosition.Zero);
            return (pixels[start] + pixels[start + 1] + pixels[start + 2]) / 3;
        }

        var plain = Brightness(false, $"forward-plus-layers-plain-{share}-{withWeights}-{tileSize}.png");
        var layered = Brightness(true, $"forward-plus-layers-laid-{share}-{withWeights}-{tileSize}.png");

        if (darker)
            Assert.That(layered, Is.LessThan(plain - 15), $"layered: {layered}, plain {plain}");
        else
            Assert.That(layered, Is.EqualTo(plain).Within(EvenWithin), $"layered: {layered}, plain {plain}");
    }

    // One quad laid by its layers drawn from a mesh at the origin, then from a mesh whose origin stands some whole tiles
    // and a bit away, its points moved back by as much: the same pixels - the layers' hexes are counted from the
    // parent's origin, so pieces of one ground meet with no seam however far out they stand.
    [Test]
    public void ALayersTiles_RunOnAcrossMeshesStandingApart()
    {
        LightTheQuadFromAbove();
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        using var speckled = SpeckledPng(64);
        using var tile = Adamantium.Graphics.Texture.Load(device, speckled, LinearPicture);
        using var shares = SolidPng(4, 255, 0, 0, 0);
        using var weights = Adamantium.Graphics.Texture.Load(device, shares, LinearPicture);
        var layers = new SurfaceLayers([tile], 0.5f);
        var away = new Vector3<double>(13.3, -7.15, 0);

        var atOrigin = LayeredQuadPixels(QuadFacingTheCamera(true, false), WorldPosition.Zero, layers, weights,
            "forward-plus-layers-at-origin.png");
        var standingAway = LayeredQuadPixels(QuadMovedBy(-away), new WorldPosition(away.X, away.Y, away.Z), layers,
            weights, "forward-plus-layers-standing-away.png");

        var worst = 0;
        for (var step = 0; step < 21; step++)
        {
            var start = PixelStart(_output.Camera, new WorldPosition((step - 10) * 0.08, (step - 10) * 0.05, 0));
            for (var channel = 0; channel < 3; channel++)
                worst = Math.Max(worst, Math.Abs(atOrigin[start + channel] - standingAway[start + channel]));
        }

        Assert.That(worst, Is.LessThanOrEqualTo(EvenWithin), "the same pixels from either mesh");
    }

    private void LightTheQuadFromAbove()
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
    }

    // The frame's pixels with a quad of mesh standing at position, laid by layers where weights says.
    private byte[] LayeredQuadPixels(Mesh mesh, WorldPosition position, SurfaceLayers layers,
        Adamantium.Graphics.Texture weights, string savedAs)
    {
        var scene = _universe.EntityWorld.MainScene;
        var quad = new Entity(null, "Quad");
        quad.Transform.Position = position;
        quad.AddComponent(new MeshData { Mesh = mesh });
        quad.AddComponent(new Material
        {
            Lighting = LightingModel.PBR, DiffuseColor = Vector4F.One, RoughnessFactor = 1, Faces = MaterialFaces.Both,
            Layers = layers, LayerWeights = weights
        });
        _universe.EntityWorld.EntityManager.AddEntity(quad, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), savedAs);
        _universe.EntityWorld.EntityManager.RemoveEntity(quad);
        return pixels;
    }

    // The quad facing the camera, its points moved by offset.
    private static Mesh QuadMovedBy(Vector3<double> offset)
    {
        var mesh = QuadFacingTheCamera(true, false);
        var points = (Vector3<double>[])mesh.Points.Clone();
        for (var i = 0; i < points.Length; i++)
            points[i] += offset;

        mesh.SetPoints(points);
        return mesh;
    }

    // A layer's tile whose brightness changes from texel to texel, its normal unbent and its roughness as it is.
    private static MemoryStream SpeckledPng(int side)
    {
        using var image = Image.New2D((uint)side, (uint)side, SurfaceFormat.R8G8B8A8.UNorm);
        var texels = new byte[side * side * 4];
        var random = new Random(5);
        for (var at = 0; at < texels.Length; at += 4)
        {
            texels[at] = 128;
            texels[at + 1] = 128;
            texels[at + 2] = 128;
            texels[at + 3] = (byte)random.Next(32, 224);
        }

        System.Runtime.InteropServices.Marshal.Copy(texels, 0, image.GetPixelBuffer(0, 0).DataPointer, texels.Length);
        var stream = new MemoryStream();
        image.Save(stream, ImageFileType.Png);
        stream.Position = 0;
        return stream;
    }
}
