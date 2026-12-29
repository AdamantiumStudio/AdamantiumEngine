using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.MediaPlayer;

/// <summary>What the system shows of what the application plays: in the Control Center, on the lock screen.</summary>
public static class MPNowPlayingInfoCenter
{
    /// <summary>MPMediaItemPropertyTitle, an NSString.</summary>
    public const string Title = "title";

    /// <summary>MPMediaItemPropertyArtist, an NSString.</summary>
    public const string Artist = "artist";

    /// <summary>MPMediaItemPropertyAlbumTitle, an NSString.</summary>
    public const string AlbumTitle = "albumTitle";

    /// <summary>MPMediaItemPropertyPlaybackDuration, in seconds.</summary>
    public const string Duration = "playbackDuration";

    /// <summary>Where in it the playback was as this was told, in seconds: the system counts on from there.</summary>
    public const string ElapsedTime = "MPNowPlayingInfoPropertyElapsedPlaybackTime";

    /// <summary>How fast it plays: 1 as it is, 0 while paused.</summary>
    public const string Rate = "MPNowPlayingInfoPropertyPlaybackRate";

    /// <summary>1 for a stream with no beginning and no end.</summary>
    public const string IsLiveStream = "MPNowPlayingInfoPropertyIsLiveStream";

    private static readonly IntPtr Class = MediaPlayerFramework.GetClass("MPNowPlayingInfoCenter");
    private static readonly IntPtr DefaultCenterSelector = ObjCRuntime.RegisterSelector("defaultCenter");
    private static readonly IntPtr SetInfoSelector = ObjCRuntime.RegisterSelector("setNowPlayingInfo:");

    /// <summary>Has the system show <paramref name="info"/>, an NSDictionary under the keys here, which it copies; null
    /// for nothing.</summary>
    public static void SetInfo(IntPtr info) =>
        NSObject.Send(NSObject.Send(Class, DefaultCenterSelector), SetInfoSelector, info);
}
