using Adamantium.Mathematics;

namespace Adamantium.ECS.Components;

/// <summary>Where a camera stood and how it looked, saved to show another camera so (<see cref="Camera.ShowFrom"/>).
/// </summary>
public sealed class CameraView
{
    public Vector3<double> Position { get; set; }

    /// <summary>The camera's own rotation.</summary>
    public QuaternionF Rotation { get; set; } = QuaternionF.Identity;

    public CameraProjectionType Projection { get; set; } = CameraProjectionType.Perspective;

    public bool IsIsometric { get; set; }

    /// <summary>How far ahead the point it turned about was; 0 for the camera's own.</summary>
    public double FocusDistance { get; set; }

    /// <summary>How much of the world a flat view took in, along each axis; zero in perspective.</summary>
    public Vector2F OrthoScale { get; set; }
}
