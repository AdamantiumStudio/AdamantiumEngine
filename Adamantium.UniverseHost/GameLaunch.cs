using Adamantium.ECS;
using Adamantium.ECS.Components;

namespace Adamantium.UniverseHost;

/// <summary>What a <see cref="GamePlayer"/> plays: a scene, the folders of its content and the game's code.</summary>
public sealed class GameLaunch
{
    /// <summary>The scene's file, full path.</summary>
    public string ScenePath { get; init; }

    /// <summary>The folders the game's assets are looked for in, full paths, the first of them first.</summary>
    public IReadOnlyList<string> ContentFolders { get; init; } = [];

    /// <summary>The game's assemblies, full paths, in the order they depend on each other.</summary>
    public IReadOnlyList<string> CodeAssemblies { get; init; } = [];

    /// <summary>The sections of the game project's settings (<see cref="LaunchSections"/>); none for the defaults.
    /// </summary>
    public IReadOnlyList<LaunchSection> Sections { get; init; } = [];

    /// <summary>Where a scene with no camera is seen from; null for the output's own camera as it stands.</summary>
    public CameraView View { get; init; }
}
