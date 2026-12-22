using System;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

/// <summary>New pixels for one rectangle of one layer and mip level of a texture, tightly packed rows in the texture's
/// own format - of NV12, the rectangle's Y' rows then its CbCr rows, its edges even.</summary>
public readonly record struct TextureRegionUpdate(
    uint Layer,
    uint Level,
    int X,
    int Y,
    uint Width,
    uint Height,
    ReadOnlyMemory<byte> Pixels)
{
    /// <summary>Throws unless it fits <paramref name="texture"/>; NV12 fits a caller that copies planes.</summary>
    public void CheckFits(ITexture texture, bool inPlanes = false)
    {
        var format = texture.SurfaceFormat;
        var planar = format.PlaneCount > 1;
        if (planar && (!inPlanes || format.Value != PixelFormat.G8_B8R8_2PLANE_420_UNORM))
        {
            throw new NotSupportedException($"A texture of {format} takes no regions here: its planes do not.");
        }

        if (planar && (X % 2 != 0 || Y % 2 != 0 || Width % 2 != 0 || Height % 2 != 0))
        {
            throw new ArgumentException($"{Width}x{Height} at ({X}, {Y}) of NV12: its color is one to 2 by 2 pixels, " +
                                        "so a region's edges are even.");
        }

        if (texture.ImageAspect != TextureAspects.Color)
        {
            throw new NotSupportedException($"Only color textures take regions; this one is {texture.ImageAspect}.");
        }

        if (!planar && format.IsCompressed)
        {
            throw new NotSupportedException($"A compressed texture ({format}) takes no regions of texels.");
        }

        CheckPlace(texture.Description);
        CheckLength(planar, format.SizeInBytes);
    }

    private void CheckPlace(TextureDescription texture)
    {
        var layers = Math.Max(1u, texture.ArrayLayers);
        var levels = Math.Max(1u, texture.MipLevels);
        if (Layer >= layers || Level >= levels)
        {
            throw new ArgumentOutOfRangeException(nameof(Layer),
                $"Layer {Layer}, level {Level} is not in a texture of {layers} layers and {levels} levels.");
        }

        var width = Math.Max(1u, texture.Width >> (int)Level);
        var height = Math.Max(1u, texture.Height >> (int)Level);
        if (X < 0 || Y < 0 || Width == 0 || Height == 0 || X + Width > width || Y + Height > height)
        {
            throw new ArgumentOutOfRangeException(nameof(X),
                $"{Width}x{Height} at ({X}, {Y}) does not fit level {Level} ({width}x{height}).");
        }
    }

    private void CheckLength(bool planar, int pixelSize)
    {
        var texels = (long)Width * Height;
        if (planar && Pixels.Length != texels * 3 / 2)
        {
            throw new ArgumentException($"{Pixels.Length} bytes given for {Width}x{Height} pixels of NV12, " +
                                        $"which take {texels * 3 / 2}: Y' rows, then CbCr rows.");
        }

        if (!planar && Pixels.Length != texels * pixelSize)
        {
            throw new ArgumentException(
                $"{Pixels.Length} bytes given for {Width}x{Height} pixels of {pixelSize} bytes.");
        }
    }
}
