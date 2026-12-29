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

    /// <summary>Where it stood when the entities were last stood: where one is set by hand since is told against
    /// that.</summary>
    public WorldPosition PositionAsPlaced { get; private set; }

    /// <summary>How it was turned when the entities were last stood.</summary>
    public Quaternion<double> RotationAsPlaced { get; private set; }

    /// <summary>The number of the last look over the scene's gravity sources that found this one.</summary>
    public long SeenInLook { get; set; }

    /// <summary>Has it stand at <paramref name="position"/> in the world, turned by
    /// <paramref name="rotation"/>.</summary>
    public void Stand(WorldPosition position, Quaternion<double> rotation)
    {
        Position = position;
        Rotation = rotation;
    }

    /// <summary>Takes where it stands now as where the entities were last stood.</summary>
    public void TakeAsPlaced()
    {
        PositionAsPlaced = Position;
        RotationAsPlaced = Rotation;
    }

    /// <summary>How <paramref name="world"/> stands in the frame - as it stands <paramref name="now"/>, or as it stood
    /// when the entities were last stood - the way from the frame's origin taken exactly.</summary>
    public WorldPose FromWorld(WorldPose world, bool now)
    {
        var inFrame = world.RelativeTo(now ? Position : PositionAsPlaced)
                      * Matrix4x4.CreateFromQuaternion(Quaternion<double>.Conjugate(now ? Rotation : RotationAsPlaced));
        return new WorldPose(new WorldPosition(inFrame.TranslationVector), inFrame);
    }
}
