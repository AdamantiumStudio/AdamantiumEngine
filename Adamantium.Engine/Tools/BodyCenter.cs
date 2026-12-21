using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Tools;

/// <summary>Where a body's center of mass is placed, as the editor's handles change it.</summary>
/// <param name="HasCenterOfMass">Whether it is placed by hand; if not, it is the colliders' middle.</param>
/// <param name="CenterOfMass">Where it is placed, in the entity's own axes.</param>
public readonly record struct BodyCenter(bool HasCenterOfMass, Vector3F CenterOfMass)
{
    /// <summary>Where <paramref name="body"/>'s center of mass is placed now.</summary>
    public static BodyCenter Of(RigidBody body) => new(body.HasCenterOfMass, body.CenterOfMass);

    /// <summary>Places <paramref name="body"/>'s center of mass so; on the world's thread.</summary>
    public void ApplyTo(RigidBody body)
    {
        // The place last: turned on with none placed, a body takes its colliders' middle.
        body.HasCenterOfMass = HasCenterOfMass;
        body.CenterOfMass = CenterOfMass;
    }
}
