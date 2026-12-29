using System;
using System.Runtime.InteropServices;

namespace Adamantium.Apple.Foundation;

/// <summary>The run loop of the calling thread: on the main one, what the system hands the application its events
/// through.</summary>
public static class CFRunLoop
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>The mode a loop runs in while nothing is being tracked (kCFRunLoopDefaultMode).</summary>
    public static readonly IntPtr DefaultMode = NSString.Create("kCFRunLoopDefaultMode");

    /// <summary>Every mode a loop usually runs in: the constant itself, which Core Foundation knows by its address.
    /// </summary>
    internal static readonly IntPtr CommonModes = Marshal.ReadIntPtr(
        NativeLibrary.GetExport(NativeLibrary.Load(CoreFoundation), "kCFRunLoopCommonModes"));

    /// <summary>Runs the loop in <paramref name="mode"/> for up to <paramref name="seconds"/>, or until one thing that
    /// came is handled when <paramref name="returnsAfterSource"/>. With no seconds it handles what waits already. May
    /// be called from within the loop itself.</summary>
    public static CFRunLoopResult RunInMode(IntPtr mode, double seconds, bool returnsAfterSource) =>
        CFRunLoopRunInMode(mode, seconds, returnsAfterSource ? (byte)1 : (byte)0);

    [DllImport(CoreFoundation)]
    private static extern CFRunLoopResult CFRunLoopRunInMode(IntPtr mode, double seconds,
        byte returnAfterSourceHandled);
}
