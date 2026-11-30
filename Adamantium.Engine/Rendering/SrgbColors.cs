using System;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>Colors given as the screen shows them - sRGB - taken into linear light, for a frame that holds it.</summary>
public static class SrgbColors
{
    /// <summary>Whether a frame of <paramref name="format"/> takes linear light: one of floats holds it as it is, one of
    /// an sRGB format encodes it as it is written. Any other takes what the screen shows.</summary>
    public static bool TakeLinearLight(SurfaceFormat format) => (Format)format is Format.R16G16B16A16_SFLOAT
        or Format.R32G32B32A32_SFLOAT or Format.B10G11R11_UFLOAT_PACK32 or Format.R8G8B8A8_SRGB or Format.B8G8R8A8_SRGB
        or Format.A8B8G8R8_SRGB_PACK32;

    public static float ToLinear(float srgb) =>
        srgb <= 0.04045f ? srgb / 12.92f : MathF.Pow((srgb + 0.055f) / 1.055f, 2.4f);

    public static Vector3F ToLinear(Vector3F srgb) => new(ToLinear(srgb.X), ToLinear(srgb.Y), ToLinear(srgb.Z));

    /// <summary>The color in linear light, its alpha as it is.</summary>
    public static Vector4F ToLinear(Vector4F srgb) => new(ToLinear(srgb.X), ToLinear(srgb.Y), ToLinear(srgb.Z), srgb.W);
}
