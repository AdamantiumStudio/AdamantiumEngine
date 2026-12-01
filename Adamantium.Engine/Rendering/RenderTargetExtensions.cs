using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>Colors given in sRGB, as the screen shows them, brought to the color space of the target drawn into.</summary>
internal static class RenderTargetExtensions
{
    /// <summary>Whether <paramref name="target"/> is written in the linear color space.</summary>
    public static bool SupportsLinearColorSpace(this IRenderTarget target) =>
        target is { SurfaceFormat.SupportsLinearColorSpace: true };

    /// <summary>An sRGB <paramref name="color"/> in the color space of <paramref name="target"/>: decoded for a linear
    /// one, as it is otherwise.</summary>
    public static Vector3F ToTargetColorSpace(this IRenderTarget target, Vector3F color) =>
        target.SupportsLinearColorSpace() ? Color.ToLinear(color) : color;

    /// <summary>An sRGB <paramref name="color"/> in the color space of <paramref name="target"/>, its alpha as it is.
    /// </summary>
    public static Vector4F ToTargetColorSpace(this IRenderTarget target, Vector4F color) =>
        target.SupportsLinearColorSpace() ? Color.ToLinear(color) : color;
}
