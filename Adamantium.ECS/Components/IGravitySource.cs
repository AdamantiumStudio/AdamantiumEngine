namespace Adamantium.ECS.Components;

/// <summary>A component whose entity is a body so big that it pulls others toward its center: in a game the physics
/// pulls what moves within its reach by its gravity in place of the scene's, and has it go and turn with the entity -
/// ground that spins or flies carries what stands on it. The entity may be scaled evenly, not skewed or mirrored.</summary>
public interface IGravitySource : IComponent, IEntityOwner
{
    /// <summary>Whether it pulls at all; one that does not is no frame to move with either.</summary>
    bool IsEnabled { get; }

    /// <summary>The pull at <see cref="SurfaceRadius"/>, in meters per second squared; zero for none.</summary>
    float SurfaceGravity { get; }

    /// <summary>How far its surface is from its center, in meters, before the entity's scale.</summary>
    double SurfaceRadius { get; }

    /// <summary>How far from its center it pulls, in meters, before the entity's scale.</summary>
    double GravityReach { get; }

    /// <summary>Whether its ground is there under every body about to stand on it: the physics steps nothing until it
    /// is, so none falls through ground still being made.</summary>
    bool IsGroundReady { get; }
}
