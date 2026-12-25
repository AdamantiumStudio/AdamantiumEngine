namespace Adamantium.ECS.Components;

/// <summary>A component whose entity the player can be put in charge of - a vehicle, a crane, a character. Of a scene's
/// the player is in charge of one at a time, <see cref="Scene.PlayerControlled"/>; the others are left to the game's
/// own code.</summary>
public interface IPlayerControlled : IComponent
{
    /// <summary>The entity the player is put in charge of.</summary>
    Entity Owner { get; }

    /// <summary>Whether it works at all; the player is in charge of none that is off.</summary>
    bool IsEnabled { get; }

    /// <summary>Whether it asks for the player. Turned on in a scene, it takes the player from the one they were in
    /// charge of (<see cref="Scene.PutPlayerInChargeOf"/>).</summary>
    bool IsPlayerControlled { get; set; }

    /// <summary>The full name of the HUD drawn while the player is in charge of it, a type of the game's code; null for
    /// <see cref="StandardHud"/>, empty for none.</summary>
    string Hud { get; }

    /// <summary>The HUD it comes with, its type's name with its assembly's; null when it comes with none.</summary>
    string StandardHud { get; }
}
