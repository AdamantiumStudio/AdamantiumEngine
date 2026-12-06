using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>Where a tree of controls stands on the screen: its entity's point projected by the camera, and the root
/// over it.</summary>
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

    /// <summary>Where a root of <paramref name="size"/> stands: the middle of its bottom edge on <paramref name="anchor"/>,
    /// on whole pixels, so text and edges stay sharp.</summary>
    public static RectangleF Over(Vector2F anchor, SizeF size) =>
        new(MathF.Round(anchor.X - size.Width / 2), MathF.Round(anchor.Y) - size.Height, size.Width, size.Height);
}
