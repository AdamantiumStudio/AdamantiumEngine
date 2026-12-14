using System;

namespace Adamantium.Mathematics;

/// <summary>
/// Where something stands in the world and how it is turned and scaled there: its origin as a
/// <see cref="WorldPosition"/>, exact however far out, and its turn and scale as a matrix with no way in it. A matrix of
/// the whole is only ever given against an origin (<see cref="RelativeTo"/>), so no number far from the world's origin
/// is rounded before the way from a near one is taken.
/// </summary>
public readonly struct WorldPose : IEquatable<WorldPose>
{
    private readonly Matrix4x4<double> linear;

    /// <summary>A pose at <paramref name="position"/>, turned and scaled by <paramref name="linear"/> - whose way, if
    /// any, is left out.</summary>
    public WorldPose(WorldPosition position, in Matrix4x4<double> linear)
    {
        Position = position;
        var turned = linear;
        turned.TranslationVector = Vector3<double>.Zero;
        this.linear = turned;
    }

    /// <summary>At the world's origin, neither turned nor scaled.</summary>
    public static WorldPose Identity => new(WorldPosition.Zero, Matrix4x4<double>.Identity);

    /// <summary>Where its origin stands in the world.</summary>
    public WorldPosition Position { get; }

    /// <summary>How it is turned and scaled: its rows the axes of its frame in the world's, its way nought.</summary>
    public Matrix4x4<double> Linear => linear;

    /// <summary>The pose of what <paramref name="local"/> places in this one's frame: its turn and scale after its
    /// own, its origin where this one's frame has the way of <paramref name="local"/>.</summary>
    public WorldPose Place(in Matrix4x4<double> local) =>
        new(Position + Vector3<double>.TransformNormal(local.TranslationVector, linear), local * linear);

    /// <summary>The point at <paramref name="local"/> in its frame, in the world.</summary>
    public WorldPosition Transform(Vector3<double> local) => Position + Vector3<double>.TransformNormal(local, Linear);

    /// <summary>The direction <paramref name="local"/> of its frame, in the world's, scaled as its frame is.</summary>
    public Vector3<double> TransformNormal(Vector3<double> local) => Vector3<double>.TransformNormal(local, Linear);

    /// <summary>Where <paramref name="point"/> of the world is in its frame; nought where its frame is flat.</summary>
    public Vector3<double> ToLocal(WorldPosition point)
    {
        var inverse = Matrix4x4<double>.Invert(Linear);
        return inverse == Matrix4x4<double>.Zero
            ? Vector3<double>.Zero
            : Vector3<double>.TransformNormal(point - Position, inverse);
    }

    /// <summary>The whole as one matrix, its way from <paramref name="origin"/> taken exactly: the frame of something
    /// near <paramref name="origin"/> - a camera, the other of a pair.</summary>
    public Matrix4x4<double> RelativeTo(WorldPosition origin)
    {
        var matrix = Linear;
        matrix.TranslationVector = Position - origin;
        return matrix;
    }

    public static bool operator ==(WorldPose left, WorldPose right) => left.Equals(right);

    public static bool operator !=(WorldPose left, WorldPose right) => !left.Equals(right);

    public bool Equals(WorldPose other) => Position == other.Position && Linear == other.Linear;

    public override bool Equals(object obj) => obj is WorldPose other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Position, Linear);

    public override string ToString() => $"{Position} / {Linear}";
}
