using System;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>Colors given as the screen shows them - sRGB - taken into linear light, for a frame that holds it.</summary>
public static class SrgbColors
{
    public static float ToLinear(float srgb) =>
        srgb <= 0.04045f ? srgb / 12.92f : MathF.Pow((srgb + 0.055f) / 1.055f, 2.4f);

    public static Vector3F ToLinear(Vector3F srgb) => new(ToLinear(srgb.X), ToLinear(srgb.Y), ToLinear(srgb.Z));

    /// <summary>The color in linear light, its alpha as it is.</summary>
    public static Vector4F ToLinear(Vector4F srgb) => new(ToLinear(srgb.X), ToLinear(srgb.Y), ToLinear(srgb.Z), srgb.W);
}
