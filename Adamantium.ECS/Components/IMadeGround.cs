namespace Adamantium.ECS.Components;

/// <summary>A component whose ground is made while the program runs - a generated terrain, a planet - and may not be
/// there yet as a game starts.</summary>
public interface IMadeGround : IComponent, IEntityOwner
{
    /// <summary>Whether it is in use at all; one that is not is waited for by nothing.</summary>
    bool IsEnabled { get; }

    /// <summary>Whether its ground is there under every body about to stand on it: the physics steps nothing until it
    /// is, so none falls through ground still being made.</summary>
    bool IsGroundReady { get; }
}
