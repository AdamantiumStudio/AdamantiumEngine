namespace Adamantium.Pulsar;

/// <summary>Who hears the voices placed in space: which way their right ear, the top of their head and their face point - axes of any length but none, square to each other -, and how they move, in meters a second.</summary>
public readonly record struct Listener()
{
    public Vector3F Right { get; init; } = Vector3F.UnitX;

    public Vector3F Up { get; init; } = -Vector3F.UnitY;

    public Vector3F Forward { get; init; } = Vector3F.UnitZ;

    public Vector3F Velocity { get; init; }
}
