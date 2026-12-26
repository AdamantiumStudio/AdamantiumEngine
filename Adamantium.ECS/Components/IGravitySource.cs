namespace Adamantium.ECS.Components;

/// <summary>A component whose entity is a body so big that it pulls others toward its center: in a game the physics
/// pulls what moves within its reach by its gravity in place of the scene's, and has it go and turn with the entity -
/// ground that spins or flies carries what stands on it. One not enabled pulls nothing and is no frame to move with.
/// The entity may be scaled evenly, not skewed or mirrored.</summary>
public interface IGravitySource : IMadeGround
{
    /// <summary>The pull at <see cref="SurfaceRadius"/>, in meters per second squared; zero for none.</summary>
    float SurfaceGravity { get; }

    /// <summary>How far its surface is from its center, in meters, before the entity's scale.</summary>
    double SurfaceRadius { get; }

    /// <summary>How far from its center it pulls, in meters, before the entity's scale.</summary>
    double GravityReach { get; }
}
