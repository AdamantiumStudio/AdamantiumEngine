using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core;

/// <summary>What shaders are given to place things with. Everything is worked out with Y down, as on Vulkan; a device
/// whose clip space has Y up gets it turned over here, as it is handed to an effect.</summary>
public static class ClipSpace
{
    /// <summary>The matrix whose result <paramref name="device"/> takes as a position.</summary>
    public static Matrix4x4F ToClipSpace(this IGraphicsDevice device, Matrix4x4F matrix)
    {
        if (!device.IsClipSpaceYUp)
        {
            return matrix;
        }

        matrix.M12 = -matrix.M12;
        matrix.M22 = -matrix.M22;
        matrix.M32 = -matrix.M32;
        matrix.M42 = -matrix.M42;
        return matrix;
    }

    /// <summary>A box (.xy its corner, .zw its size) in pixels of a viewport <paramref name="height"/> tall, from the
    /// edge where clip space begins.</summary>
    public static Vector4F ToClipSpace(this IGraphicsDevice device, Vector4F box, float height) =>
        device.IsClipSpaceYUp ? new Vector4F(box.X, height - box.Y, box.Z, -box.W) : box;

    /// <summary>A distance to one side of an edge, a side that changes over with Y.</summary>
    public static float ToClipSpace(this IGraphicsDevice device, float aside) =>
        device.IsClipSpaceYUp ? -aside : aside;
}
