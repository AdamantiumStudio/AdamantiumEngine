using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>Smooth noise in a volume that repeats every way, worked out once: a shader samples it instead of hashing.</summary>
internal static class NoiseVolume
{
    /// <summary>Texels along each side.</summary>
    public const uint Side = 64;

    /// <summary>The noise's cells along each side: four texels a cell, so sampling between texels stays smooth.</summary>
    public const int Cells = 16;

    public static Texture Make(IGraphicsDevice device)
    {
        var random = new Random(1);
        var corners = new float[Cells * Cells * Cells];
        for (var i = 0; i < corners.Length; i++)
        {
            corners[i] = random.NextSingle();
        }

        var texels = new byte[Side * Side * Side];
        const float cellsPerTexel = (float)Cells / Side;
        for (var z = 0; z < Side; z++)
        {
            for (var y = 0; y < Side; y++)
            {
                for (var x = 0; x < Side; x++)
                {
                    var noise = MeasureNoise(corners, new Vector3F(x, y, z) * cellsPerTexel);
                    texels[(z * Side + y) * Side + x] = (byte)MathF.Round(noise * 255f);
                }
            }
        }

        return Texture.CreateFrom(device, new TextureDescription
        {
            Width = Side, Height = Side, Depth = Side, ArrayLayers = 1, MipLevels = 1, Samples = MSAALevel.None,
            Format = Format.R8_UNORM, InitialLayout = ImageLayout.Undefined,
            DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal, ImageType = ImageType._3d,
            ImageAspect = ImageAspectFlagBits.ColorBit, Dimension = TextureDimension.Texture3D,
            Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit
        }, texels);
    }

    // The corners' values blended with a smooth step each way, the lattice wrapping round at its edges.
    private static float MeasureNoise(float[] corners, Vector3F at)
    {
        var cellX = (int)at.X;
        var cellY = (int)at.Y;
        var cellZ = (int)at.Z;
        var blendX = Ease(at.X - cellX);
        var blendY = Ease(at.Y - cellY);
        var blendZ = Ease(at.Z - cellZ);
        var nearZ = Lerp(
            Lerp(Corner(corners, cellX, cellY, cellZ), Corner(corners, cellX + 1, cellY, cellZ), blendX),
            Lerp(Corner(corners, cellX, cellY + 1, cellZ), Corner(corners, cellX + 1, cellY + 1, cellZ), blendX),
            blendY);
        var farZ = Lerp(
            Lerp(Corner(corners, cellX, cellY, cellZ + 1), Corner(corners, cellX + 1, cellY, cellZ + 1), blendX),
            Lerp(Corner(corners, cellX, cellY + 1, cellZ + 1), Corner(corners, cellX + 1, cellY + 1, cellZ + 1), blendX),
            blendY);
        return Lerp(nearZ, farZ, blendZ);
    }

    private static float Corner(float[] corners, int x, int y, int z) =>
        corners[((z % Cells) * Cells + y % Cells) * Cells + x % Cells];

    private static float Ease(float part) => part * part * part * (part * (part * 6f - 15f) + 10f);

    private static float Lerp(float from, float to, float amount) => from + (to - from) * amount;
}
