using System;
using Adamantium.DarkMatter.Shapes;

namespace Adamantium.DarkMatter;

/// <summary>What a body is when it is added to a world: its shape, how it moves, where it stands and what it is made
/// of. Read once by <see cref="IPhysicsWorld.Add(BodyDescription)"/>, so one description can add many
/// bodies.</summary>
internal sealed class BodyDescription
{
    /// <summary>How the body moves.</summary>
    public BodyKind Kind { get; set; } = BodyKind.Dynamic;

    /// <summary>The shape the body collides with, given around the body's origin; a
    /// <see cref="CompoundCollisionShape"/> for a body of many.</summary>
    public CollisionShape Shape { get; set; }

    /// <summary>The frame of reference it stands in: 0 for the world.</summary>
    public int Frame { get; set; }

    /// <summary>Where the body's origin stands.</summary>
    public WorldPosition Position { get; set; }

    /// <summary>How the body is turned.</summary>
    public QuaternionF Rotation { get; set; } = QuaternionF.Identity;

    /// <summary>The velocity the body's center of mass starts at, in meters per second; a dynamic body added asleep
    /// starts still.</summary>
    public Vector3F LinearVelocity { get; set; }

    /// <summary>The spin the body starts at, in radians per second around each world axis, cut to the world's
    /// <see cref="IPhysicsWorld.MaxAngularSpeed"/>; a dynamic body added asleep starts still.</summary>
    public Vector3F AngularVelocity { get; set; }

    /// <summary>The density the mass follows from, in kilograms per cubic meter; water by default.</summary>
    public float Density { get; set; } = 1000f;

    /// <summary>The mass in kilograms, in place of the one <see cref="Density"/> gives; zero to use the density.</summary>
    public float Mass { get; set; }

    /// <summary>Where the body's center of mass stands in its own axes, in place of its shape's middle by volume; none
    /// for the shape's. Its moments of inertia stay its shape's.</summary>
    public Vector3F? CenterOfMass { get; set; }

    /// <summary>How the body rubs and bounces, and its parts with none of their own.</summary>
    public PhysicsMaterial Material { get; set; } = PhysicsMaterial.Default;

    /// <summary>The layer the body collides and is met by queries on, and its parts with none of their own.</summary>
    public Layer Layer { get; set; }

    /// <summary>What each part has of its own, in the order of the compound's parts; null when no part has any.
    /// </summary>
    public PartTraits[] PartTraits { get; set; }

    /// <summary>How fast the body's velocity fades by itself, per second.</summary>
    public float LinearDamping { get; set; }

    /// <summary>How fast the body's spin fades by itself, per second.</summary>
    public float AngularDamping { get; set; }

    /// <summary>How much gravity pulls the body: 1 as the world's, 0 not at all.</summary>
    public float GravityScale { get; set; } = 1f;

    /// <summary>Whether the body may fall asleep when it comes to rest.</summary>
    public bool CanSleep { get; set; } = true;

    /// <summary>Whether a dynamic body starts awake. A kinematic body is awake while it moves, a static one never.
    /// </summary>
    public bool IsAwake { get; set; } = true;

    /// <summary>Whether two masses and densities weigh a body alike: the same mass, or with no mass the same density -
    /// a density does not count beside a mass.</summary>
    /// <summary>Throws for a center of mass given that is not finite.</summary>
    internal static void RequireCenter(Vector3F? center, string parameterName)
    {
        if (center is { } given && !(float.IsFinite(given.X) && float.IsFinite(given.Y) && float.IsFinite(given.Z)))
            throw new ArgumentOutOfRangeException(parameterName, given, "The center of mass must be finite.");
    }

    public static bool AreWeighedAlike(float firstMass, float firstDensity, float secondMass, float secondDensity) =>
        firstMass > 0 || secondMass > 0 ? firstMass == secondMass : firstDensity == secondDensity;
}
