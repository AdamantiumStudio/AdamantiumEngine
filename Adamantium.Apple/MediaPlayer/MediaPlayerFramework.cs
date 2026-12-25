using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.MediaPlayer;

/// <summary>MediaPlayer, whose classes the Objective-C runtime knows only once it is loaded.</summary>
internal static class MediaPlayerFramework
{
    private static readonly IntPtr Library =
        NativeLibrary.Load("/System/Library/Frameworks/MediaPlayer.framework/MediaPlayer");

    /// <summary>The class <paramref name="name"/> of MediaPlayer.</summary>
    internal static IntPtr GetClass(string name)
    {
        GC.KeepAlive(Library);
        return ObjCFrameworks.GetClass(name);
    }
}
