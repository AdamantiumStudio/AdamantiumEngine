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

    public WorldPosition Position { get; private set; }

    public Quaternion<double> Rotation { get; private set; }

    /// <summary>The world as it stands in the frame now.</summary>
    public Matrix4x4<double> FromWorld { get; private set; }

    /// <summary>The world as it stood in the frame when the entities were last stood: where one is set by hand since is
    /// told against that.</summary>
    public Matrix4x4<double> FromWorldAsPlaced { get; set; }

    /// <summary>The number of the last look over the scene's gravity sources that found this one.</summary>
    public long SeenInLook { get; set; }

    /// <summary>Has it stand at <paramref name="position"/> in the world, turned by
    /// <paramref name="rotation"/>.</summary>
    public void Stand(WorldPosition position, Quaternion<double> rotation)
    {
        Position = position;
        Rotation = rotation;
        FromWorld = Matrix4x4.CreateTranslation(-position.ToVector())
                    * Matrix4x4.CreateFromQuaternion(Quaternion<double>.Conjugate(rotation));
    }
}
