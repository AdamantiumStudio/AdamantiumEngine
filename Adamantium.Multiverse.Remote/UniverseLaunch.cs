namespace Adamantium.Multiverse.Remote;

/// <summary>What a universe host plays: a scene, the folders of its content, the game's assemblies - loaded by path, the
/// PDB beside each, in the order they depend on each other - and the size it draws at first.</summary>
public sealed class UniverseLaunch
{
    public string ScenePath { get; set; }

    /// <summary>The sections of the game project's settings - each part of the game's, under the name it reads it by -
    /// the game is started with (<see cref="Adamantium.ECS.LaunchSections"/>); none for the defaults.</summary>
    public Adamantium.ECS.LaunchSection[] Sections { get; set; } = [];

    /// <summary>Where the viewer looked from: the scene is seen from there while it has no camera; null for the host's
    /// own camera.</summary>
    public Adamantium.ECS.Components.CameraView View { get; set; }

    public string[] ContentFolders { get; set; } = [];

    public string[] CodeAssemblies { get; set; } = [];

    public uint Width { get; set; } = 1280;

    public uint Height { get; set; } = 720;

    public FrameSharing FrameSharing { get; set; } = FrameSharing.Auto;

    /// <summary>The GPU the viewer draws on (<c>GraphicsAdapter.DeviceUuid</c>); the host shares GPU memory only with
    /// the same.</summary>
    public Guid ViewerDeviceUuid { get; set; }

    /// <summary>The largest screen the viewer shows the frames on, in pixels: frames through memory of the process are
    /// kept in slots of its size, so a new size of them needs no new ring. 0 when unknown.</summary>
    public uint LargestScreenWidth { get; set; }

    /// <summary>See <see cref="LargestScreenWidth"/>.</summary>
    public uint LargestScreenHeight { get; set; }

    /// <summary>Whether a debugger runs the game: a thread of the host's own (<see cref="UniverseHostThreads.Drawing"/>)
    /// then draws the world where the debugger holds it, as the viewer asks at a stop
    /// (<see cref="IUniverseHostService.DrawAtBreakpoint"/>) - until the game's loop ends a frame again.</summary>
    public bool IsDebugged { get; set; }
}
