using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.MediaPlayer;

/// <summary>The commands the user gives what plays without the application's own window: in the Control Center, on the
/// lock screen, with the buttons of headphones. Each is an <see cref="MPRemoteCommand"/>.</summary>
public static class MPRemoteCommandCenter
{
    private static readonly IntPtr Class = MediaPlayerFramework.GetClass("MPRemoteCommandCenter");
    private static readonly IntPtr SharedSelector = ObjCRuntime.RegisterSelector("sharedCommandCenter");
    private static readonly IntPtr PlaySelector = ObjCRuntime.RegisterSelector("playCommand");
    private static readonly IntPtr PauseSelector = ObjCRuntime.RegisterSelector("pauseCommand");
    private static readonly IntPtr ToggleSelector = ObjCRuntime.RegisterSelector("togglePlayPauseCommand");
    private static readonly IntPtr NextSelector = ObjCRuntime.RegisterSelector("nextTrackCommand");
    private static readonly IntPtr PreviousSelector = ObjCRuntime.RegisterSelector("previousTrackCommand");
    private static readonly IntPtr ChangePositionSelector =
        ObjCRuntime.RegisterSelector("changePlaybackPositionCommand");

    public static IntPtr Play => Read(PlaySelector);

    public static IntPtr Pause => Read(PauseSelector);

    /// <summary>What a headphone's one button says.</summary>
    public static IntPtr TogglePlayPause => Read(ToggleSelector);

    public static IntPtr NextTrack => Read(NextSelector);

    public static IntPtr PreviousTrack => Read(PreviousSelector);

    /// <summary>The position dragged; its event says where to (<see cref="MPRemoteCommand.PositionOf"/>).</summary>
    public static IntPtr ChangePosition => Read(ChangePositionSelector);

    private static IntPtr Read(IntPtr command) => NSObject.Send(NSObject.Send(Class, SharedSelector), command);
}
