namespace Adamantium.ECS;

/// <summary>A section of a game project's settings a game is started with: what one part of the game - the physics,
/// a module's water - set for it, under the name that part reads it by, laid out as that part writes it. The engine
/// carries it to the game unread (<see cref="LaunchSections"/>).</summary>
public sealed class LaunchSection
{
    /// <summary>The name the section's part reads it by; a module's begins with the module's name, so two parts never
    /// share one.</summary>
    public string Name { get; set; }

    /// <summary>The section, as its part writes it.</summary>
    public byte[] Data { get; set; }
}
