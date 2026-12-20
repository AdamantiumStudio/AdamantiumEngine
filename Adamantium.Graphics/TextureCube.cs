using System;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.Graphics;

public class TextureCube : Texture
{
    private const uint Faces = 6;

    internal TextureCube(IGraphicsDevice device, Image image, TextureUsage usage, TextureLayout desiredLayout)
        : base(device, image, usage, desiredLayout)
    {
    }

    private TextureCube(IGraphicsDevice device, TextureDescription description, string name)
        : base(device, description, name)
    {
    }

    /// <summary>A cube of six square faces <paramref name="size"/> wide with <paramref name="mipLevels"/> levels, drawn
    /// into a level at a time - every face at once, after the device's <c>BeginRendering</c> of a level - and read whole
    /// as a cube; <paramref name="usage"/> adds to what it is used for - copied into, say.</summary>
    public static TextureCube New(IGraphicsDevice device, uint size, uint mipLevels, SurfaceFormat format,
        string name = "", TextureUsage usage = TextureUsage.None)
    {
        var description = new TextureDescription
        {
            Width = size,
            Height = size,
            Depth = 1,
            Dimension = TextureDimension.TextureCube,
            ArrayLayers = Faces,
            Usage = TextureUsage.ColorTarget | TextureUsage.Sampled | usage,
            Format = format,
            InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead,
            ImageTiling = TextureTiling.Optimal,
            MipLevels = Math.Max(1u, mipLevels),
            SharingMode = TextureSharing.Exclusive,
            ImageAspect = TextureAspects.Color,
            Samples = MSAALevel.None
        };
        return new TextureCube(device, description, name);
    }

    /// <summary>A cube of one <paramref name="color"/>, in linear light, on every side, a pixel a face: in half floats,
    /// which every device filters linearly.</summary>
    public static TextureCube OfColor(IGraphicsDevice device, Vector4F color)
    {
        using var image = Image.NewCube(1, 1, Format.R16G16B16A16_SFLOAT);
        var pixel = new[] { (Half)color.X, (Half)color.Y, (Half)color.Z, (Half)color.W };
        for (var face = 0; face < Faces; face++)
        {
            image.GetPixelBuffer(face, 0).SetPixels(pixel);
        }

        return new TextureCube(device, image, TextureUsage.Sampled, TextureLayout.ShaderRead);
    }

    /// <summary>A cube of the six square pictures in <paramref name="files"/>, one face each, of one size and format.
    /// </summary>
    public static TextureCube Load(IGraphicsDevice device,
        string[] files,
        TextureUsage usage = TextureUsage.Sampled,
        TextureLayout desiredLayout = TextureLayout.ColorTarget)
    {
        if (files.Length != Faces)
            throw new ArgumentOutOfRangeException(nameof(files), "Texture cube should have exactly 6 files");

        var faces = files.Select(BitmapLoader.Load).ToArray();
        var first = faces[0];
        if (first.Width != first.Height || faces.Any(face => face.Width != first.Width || face.Height != first.Height
                                                             || face.PixelFormat != first.PixelFormat))
        {
            throw new ArgumentException("The faces of a texture cube must be square, of one size and pixel format.",
                nameof(files));
        }

        using var image = Image.NewCube(first.Width, 1, first.PixelFormat);
        for (var face = 0; face < faces.Length; face++)
        {
            image.GetPixelBuffer(face, 0).SetPixels(faces[face].GetRawPixels(0));
        }

        return new TextureCube(device, image, usage, desiredLayout);
    }
}
