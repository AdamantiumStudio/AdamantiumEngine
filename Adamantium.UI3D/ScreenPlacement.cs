using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>Where a tree of controls stands on the screen: its entity's point projected by the camera, and the root
/// against it.</summary>
internal static class ScreenPlacement
{
    /// <summary>The pixel <paramref name="inRender"/> - a point less the camera's position - is drawn at, Y down, and its
    /// depth as the depth buffer holds it (reversed: 1 nearest); false when the point is behind the camera or farther
    /// than <paramref name="farthest"/> meters (0 for any distance).</summary>
    public static bool TryProject(Vector3F inRender, Vector3F forward, Matrix4x4F viewProjection, float width,
        float height, float farthest, out Vector3F pixel)
    {
        pixel = default;
        if (Vector3F.Dot(inRender, forward) <= 0 || (farthest > 0 && inRender.Length() > farthest))
        {
            return false;
        }

        pixel = Vector3F.Project(inRender, 0, 0, width, height, 0, 1, viewProjection);
        return true;
    }

    /// <summary>Where a root of <paramref name="size"/> stands against <paramref name="anchor"/>, by its alignment: to
    /// the right of the point, centered on it or to the left of it; below it, centered on it or above it. Stretched stands
    /// centered across and above it. On whole pixels, so text and edges stay sharp.</summary>
    public static RectangleF Against(Vector2F anchor, SizeF size, HorizontalAlignment horizontal,
        VerticalAlignment vertical)
    {
        var x = horizontal switch
        {
            HorizontalAlignment.Left => anchor.X,
            HorizontalAlignment.Right => anchor.X - size.Width,
            _ => anchor.X - size.Width / 2,
        };
        var y = vertical switch
        {
            VerticalAlignment.Top => anchor.Y,
            VerticalAlignment.Center => anchor.Y - size.Height / 2,
            _ => anchor.Y - size.Height,
        };
        return new RectangleF(MathF.Round(x), MathF.Round(y), size.Width, size.Height);
    }
}
