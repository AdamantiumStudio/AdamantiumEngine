namespace Adamantium.DarkMatter.Simulation;

/// <summary>Where a <see cref="ReferenceFrame"/> stands in the world now, and what is told in it and in the world
/// carried between them. The world's own frame gives everything back as it is. Touched on the caller's thread only.
/// </summary>
internal sealed class SimulatedFrame(int index)
{
    private Vector3<double> _position;
    private Quaternion<double> _rotation = Quaternion<double>.Identity;
    private Quaternion<double> _unturn = Quaternion<double>.Identity;

    public int Index { get; } = index;

    public bool IsRemoved { get; set; }

    private bool IsWorld => Index == 0;

    public void Move(WorldPosition position, Quaternion<double> rotation)
    {
        _position = position.ToVector();
        _rotation = Quaternion<double>.Normalize(rotation);
        _unturn = Quaternion<double>.Conjugate(_rotation);
    }

    public WorldPosition ToWorld(WorldPosition point) =>
        IsWorld ? point : new WorldPosition(Vector3<double>.Transform(point.ToVector(), _rotation) + _position);

    public WorldPosition FromWorld(WorldPosition point) =>
        IsWorld ? point : new WorldPosition(Vector3<double>.Transform(point.ToVector() - _position, _unturn));

    public Vector3F ToWorld(Vector3F direction) =>
        IsWorld ? direction : Vector3<double>.Transform(direction.As<double>(), _rotation).As<float>();

    public Vector3F FromWorld(Vector3F direction) =>
        IsWorld ? direction : Vector3<double>.Transform(direction.As<double>(), _unturn).As<float>();

    public Pose ToWorld(in Pose pose) =>
        IsWorld ? pose : new Pose(ToWorld(pose.Position), (_rotation * pose.Rotation.As<double>()).As<float>());

    public Pose FromWorld(in Pose pose) =>
        IsWorld ? pose : new Pose(FromWorld(pose.Position), (_unturn * pose.Rotation.As<double>()).As<float>());

    /// <summary>The turn that takes a direction told in <paramref name="other"/> into this frame.</summary>
    public QuaternionF TurnFrom(SimulatedFrame other) =>
        ReferenceEquals(this, other) ? QuaternionF.Identity : (_unturn * other._rotation).As<float>();
}
