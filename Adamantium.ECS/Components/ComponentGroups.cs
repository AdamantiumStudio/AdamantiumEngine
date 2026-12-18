namespace Adamantium.ECS.Components;

/// <summary>The groups the editor's inspector lists the engine's components in (<see cref="InspectorComponentAttribute"/>),
/// by the name the editor knows them by.</summary>
public static class ComponentGroups
{
    /// <summary>A rigid body and the colliders.</summary>
    public const string Physics = "Physics";

    /// <summary>What holds one body to another.</summary>
    public const string Joints = "Joints";

    /// <summary>What the player holds: the gamepads' vibration.</summary>
    public const string Input = "Input";

    /// <summary>What lies round the scene and lights it: the skybox and the environment captures.</summary>
    public const string Environment = "Environment";

    /// <summary>What sounds, and who hears it: the audio sources and the listener.</summary>
    public const string Audio = "Audio";

    /// <summary>What is drawn of no mesh: the particle emitters.</summary>
    public const string Effects = "Effects";
}
