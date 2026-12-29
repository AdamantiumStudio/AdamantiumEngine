using System;

namespace Adamantium.DarkMatter;

/// <summary>How gravity pulls the bodies of a <see cref="ReferenceFrame"/>: alike everywhere, or toward the frame's
/// origin as a round body's does.</summary>
public readonly record struct GravityField
{
    private readonly Vector3F _pull;
    private readonly float _surfaceGravity;
    private readonly double _surfaceRadius;

    private GravityField(Vector3F pull, float surfaceGravity, double surfaceRadius)
    {
        _pull = pull;
        _surfaceGravity = surfaceGravity;
        _surfaceRadius = surfaceRadius;
    }

    /// <summary>The same <paramref name="pull"/> everywhere, in meters per second squared.</summary>
    public static GravityField Uniform(Vector3F pull)
    {
        if (!float.IsFinite(pull.X) || !float.IsFinite(pull.Y) || !float.IsFinite(pull.Z))
            throw new ArgumentOutOfRangeException(nameof(pull), pull, "The pull must be finite.");

        return new GravityField(pull, 0, 0);
    }

    /// <summary>A ball's pull toward its center, the origin: <paramref name="surfaceGravity"/> at
    /// <paramref name="surfaceRadius"/> meters, weaker with the square of the distance above it, and in proportion to
    /// the distance within.</summary>
    public static GravityField TowardOrigin(float surfaceGravity, double surfaceRadius)
    {
        if (!float.IsFinite(surfaceGravity))
            throw new ArgumentOutOfRangeException(nameof(surfaceGravity), surfaceGravity,
                "The gravity must be finite.");

        if (!(surfaceRadius > 0) || !double.IsFinite(surfaceRadius))
            throw new ArgumentOutOfRangeException(nameof(surfaceRadius), surfaceRadius,
                "The radius must be finite, above zero.");

        return new GravityField(Vector3F.Zero, surfaceGravity, surfaceRadius);
    }

    /// <summary>The pull at <paramref name="point"/> of the frame, in meters per second squared.</summary>
    public Vector3F PullAt(WorldPosition point)
    {
        if (_surfaceRadius <= 0)
            return _pull;

        var fromCenter = point.ToVector();
        var distance = fromCenter.Length();
        if (distance <= 0)
            return Vector3F.Zero;

        var share = distance < _surfaceRadius
            ? distance / _surfaceRadius
            : _surfaceRadius / distance * (_surfaceRadius / distance);
        return (fromCenter * (-_surfaceGravity * share / distance)).As<float>();
    }
}
