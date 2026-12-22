using System;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Tools;

/// <summary>How what a tool draws in the world measures on a camera's screen.</summary>
public static class ScreenSpace
{
    internal static float UnitsPerPixel(CameraBase camera, WorldPosition worldPoint)
    {
        var projection = camera.ProjectionMatrix;
        var depth = Vector3F.Dot(worldPoint.OffsetFrom(camera.WorldPosition), camera.Forward.As<float>());
        var w = depth * projection.M34 + projection.M44;
        return 2f * Math.Abs(w) / (camera.Width * projection.M11);
    }

    /// <summary>How many units of the world a point of the screen covers at <paramref name="worldPoint"/>.</summary>
    public static float UnitsPerPoint(CameraBase camera, WorldPosition worldPoint)
    {
        return UnitsPerPixel(camera, worldPoint) * camera.PixelsPerPoint;
    }

    internal static Vector3F InRender(WorldPosition worldPoint, CameraBase camera)
    {
        return worldPoint.OffsetFrom(camera.WorldPosition);
    }

    // From its view, not its rotation: a camera locked behind what it follows keeps its rotation in that's axes.
    internal static QuaternionF Facing(CameraBase camera)
    {
        return QuaternionF.Conjugate(QuaternionF.Normalize(Quaternion.CreateFromRotationMatrix(camera.ViewMatrix)));
    }

    internal static Vector2F ToPixel(Vector3F inRender, CameraBase camera)
    {
        var pixel = Vector3F.Project(inRender, 0, 0, camera.Width, camera.Height, 0, 1, camera.ViewMatrix * camera.ProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }

    // The point at the same depth whose pixel coordinates are whole plus `phase` (0 for a pixel's corner, 0.5 for its center).
    internal static Vector3F OnPixelGrid(Vector3F inRender, CameraBase camera, float phase)
    {
        var viewProjection = camera.ViewMatrix * camera.ProjectionMatrix;
        var pixel = Vector3F.Project(inRender, 0, 0, camera.Width, camera.Height, 0, 1, viewProjection);
        pixel.X = MathF.Round(pixel.X - phase) + phase;
        pixel.Y = MathF.Round(pixel.Y - phase) + phase;
        return Vector3F.Unproject(pixel, 0, 0, camera.Width, camera.Height, 0, 1, viewProjection);
    }
}
