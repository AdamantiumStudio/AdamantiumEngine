using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.AVFAudio;

/// <summary>What the application tells the system of its sound: the session, one for the application, through which
/// goes all it plays.</summary>
public static unsafe class AVAudioSession
{
    /// <summary>AVAudioSessionCategorySoloAmbient, the system's own until another is set: unheard in silent mode.</summary>
    public const string SoloAmbient = "AVAudioSessionCategorySoloAmbient";

    /// <summary>AVAudioSessionCategoryPlayback: sound the application is there for, heard in silent mode too.</summary>
    public const string Playback = "AVAudioSessionCategoryPlayback";

    private static readonly IntPtr Library =
        NativeLibrary.Load("/System/Library/Frameworks/AVFAudio.framework/AVFAudio");
    private static readonly IntPtr SharedSelector = ObjCRuntime.RegisterSelector("sharedInstance");
    private static readonly IntPtr CategorySelector = ObjCRuntime.RegisterSelector("category");
    private static readonly IntPtr SetCategorySelector = ObjCRuntime.RegisterSelector("setCategory:error:");

    /// <summary>What kind of sound the application plays.</summary>
    public static string Category => NSString.ToManaged(NSObject.Send(Shared, CategorySelector));

    private static IntPtr Shared
    {
        get
        {
            GC.KeepAlive(Library);
            return NSObject.Send(ObjCFrameworks.GetClass("AVAudioSession"), SharedSelector);
        }
    }

    /// <summary>Says what kind of sound the application plays; false when the system does not take it.</summary>
    public static bool SetCategory(string category)
    {
        var name = NSString.Create(category);
        try
        {
            return ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, byte>)ObjCRuntime.MessageSend)(Shared,
                SetCategorySelector, name, IntPtr.Zero) != 0;
        }
        finally
        {
            NSObject.Release(name);
        }
    }
}
