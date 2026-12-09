extern alias engine;
using System.IO;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A quad in white ambient light, its picture red on its left half and blue on its right, seen just inside its left
    // edge: a repeating texture blends in the blue of its far edge there, one held to its edges stays red.
    [TestCase(TextureEdge.Repeat, true)]
    [TestCase(TextureEdge.Clamp, false)]
    public void AQuadsLeftEdge_TakesTheFarEdgesColor_OnlyWhereItsTextureRepeats(TextureEdge edge, bool blended)
    {
        _processor.Ambient = Vector3F.One;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -2.5);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var device = (Adamantium.Graphics.GraphicsDevice)_rendering.GraphicsDevice;
        using var halves = HalvesPng(8);
        using var texture = Adamantium.Graphics.Texture.Load(device, halves, LinearPicture);
        var quad = new Entity(null, "Quad");
        quad.AddComponent(new MeshData { Mesh = QuadFacingTheCamera(false, false) });
        quad.AddComponent(new Material
        {
            DiffuseColor = Vector4F.One, Texture = texture, Faces = MaterialFaces.Both, TextureEdge = edge
        });
        _universe.EntityWorld.EntityManager.AddEntity(quad, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-texture-edge-{edge}.png");
        var start = PixelStart(_output.Camera, new WorldPosition(-0.97, 0, 0));
        var red = pixels[start];
        var blue = pixels[start + 2];

        Assert.Multiple(() =>
        {
            Assert.That(red, Is.GreaterThan(100), "the quad's left half is drawn there");
            Assert.That(blue > 40, Is.EqualTo(blended), $"the far edge's blue: {blue}");
        });
    }

    // A PNG red on its left half and blue on its right.
    private static MemoryStream HalvesPng(int side)
    {
        using var image = Image.New2D((uint)side, (uint)side, SurfaceFormat.R8G8B8A8.UNorm);
        var texels = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                var at = (y * side + x) * 4;
                texels[at] = x < side / 2 ? (byte)255 : (byte)0;
                texels[at + 2] = x < side / 2 ? (byte)0 : (byte)255;
                texels[at + 3] = 255;
            }
        }

        System.Runtime.InteropServices.Marshal.Copy(texels, 0, image.GetPixelBuffer(0, 0).DataPointer, texels.Length);
        var stream = new MemoryStream();
        image.Save(stream, ImageFileType.Png);
        stream.Position = 0;
        return stream;
    }
}
