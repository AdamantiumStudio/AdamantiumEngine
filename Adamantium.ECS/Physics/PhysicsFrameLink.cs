using Adamantium.DarkMatter;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.ECS.Physics;

/// <summary>A gravity source of the game, as the service keeps it: the frame of reference its entity is for the bodies
/// in its reach.</summary>
internal sealed class PhysicsFrameLink
{
    public PhysicsFrameLink(IGravitySource source, Entity entity)
    {
        Source = source;
        Entity = entity;
    }

    public IGravitySource Source { get; }

    public Entity Entity { get; }

    public ReferenceFrame Frame { get; set; }

    public GravityField Gravity { get; set; }

    /// <summary>How far from its center it takes bodies in, its entity's scale applied.</summary>
    public double Reach { get; set; }

    /// <summary>Its entity's scale: the entities under it stand in it by their own transforms and this.</summary>
    public Matrix4x4<double> Scale { get; set; }

    public WorldPosition Position { get; set; }

    public Quaternion<double> Rotation { get; set; }

    /// <summary>The world as it stands in the frame now.</summary>
    public Matrix4x4<double> FromWorld { get; set; }

    /// <summary>The world as it stood in the frame when the entities were last stood: where one is set by hand since is
    /// told against that.</summary>
    public Matrix4x4<double> FromWorldAsPlaced { get; set; }

    /// <summary>The number of the last look over the scene's gravity sources that found this one.</summary>
    public long SeenInLook { get; set; }
}
