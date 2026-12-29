using System.Numerics;
using Adamantium.Mathematics;

namespace Adamantium.ECS.Components;

/// <summary>A turn in degrees about X, Y and Z, given back as it was typed (200 stays 200) until the turn changes; the
/// turn held in <typeparamref name="T"/>, as its owner keeps it. Stored in a field that is not readonly: <see cref="Read"/>
/// remembers in place.</summary>
internal struct TypedAngles<T> where T : unmanaged, IFloatingPointIeee754<T>
{
    private Vector3F angles;
    private Quaternion<T> anglesTurn;

    public Vector3F Read(Quaternion<T> turn)
    {
        if (turn != anglesTurn)
        {
            turn.ToYawPitchRoll(out var yaw, out var pitch, out var roll);
            angles = new Vector3F(float.CreateChecked(T.RadiansToDegrees(pitch)),
                float.CreateChecked(T.RadiansToDegrees(yaw)), float.CreateChecked(T.RadiansToDegrees(roll)));
            anglesTurn = turn;
        }

        return angles;
    }

    public Quaternion<T> Take(Vector3F value)
    {
        var turn = Mathematics.Quaternion.CreateFromYawPitchRoll(T.DegreesToRadians(T.CreateChecked(value.Y)),
            T.DegreesToRadians(T.CreateChecked(value.X)), T.DegreesToRadians(T.CreateChecked(value.Z)));
        angles = value;
        anglesTurn = turn;
        return turn;
    }
}
