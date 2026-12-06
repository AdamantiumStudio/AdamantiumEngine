using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>Where the controls of an entity stand on the screen: their entity's point projected by the camera, and the
/// controls one above another over it.</summary>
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

    /// <summary>Fills <paramref name="placed"/> with where each of <paramref name="sizes"/> stands: one above another,
    /// the first on top, <paramref name="gap"/> pixels apart, centered over <paramref name="anchor"/>, the last one's
    /// bottom on it; one of no height takes no room, nor a gap. Whole pixels, so text and edges stay sharp.</summary>
    public static void Stack(Vector2F anchor, ReadOnlySpan<SizeF> sizes, float gap, Span<RectangleF> placed)
    {
        var bottom = MathF.Round(anchor.Y);
        for (var index = sizes.Length - 1; index >= 0; index--)
        {
            var size = sizes[index];
            if (size.Height <= 0)
            {
                placed[index] = new RectangleF(MathF.Round(anchor.X), bottom, 0, 0);
                continue;
            }

            var left = MathF.Round(anchor.X - size.Width / 2);
            placed[index] = new RectangleF(left, bottom - size.Height, size.Width, size.Height);
            bottom -= size.Height + gap;
        }
    }
}
