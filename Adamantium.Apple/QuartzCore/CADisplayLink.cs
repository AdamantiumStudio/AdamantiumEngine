using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.QuartzCore;

/// <summary>Calls once for every frame of the display, in step with it.</summary>
public static unsafe class CADisplayLink
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("CADisplayLink");
    private static readonly IntPtr CreateSelector = ObjCRuntime.RegisterSelector("displayLinkWithTarget:selector:");
    private static readonly IntPtr AddSelector = ObjCRuntime.RegisterSelector("addToRunLoop:forMode:");
    private static readonly IntPtr InvalidateSelector = ObjCRuntime.RegisterSelector("invalidate");
    private static readonly IntPtr TimestampSelector = ObjCRuntime.RegisterSelector("timestamp");
    private static readonly IntPtr TargetTimestampSelector = ObjCRuntime.RegisterSelector("targetTimestamp");
    private static readonly IntPtr RunLoopClass = ObjCFrameworks.GetClass("NSRunLoop");
    private static readonly IntPtr CurrentRunLoopSelector = ObjCRuntime.RegisterSelector("currentRunLoop");

    /// <summary>On iOS, has <paramref name="selector"/> sent to <paramref name="target"/> with the link every frame,
    /// from the calling thread's run loop, which holds both until <see cref="Stop"/>.</summary>
    public static IntPtr Start(IntPtr target, string selector)
    {
        var link = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(Class,
            CreateSelector, target, ObjCRuntime.RegisterSelector(selector));
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(link, AddSelector,
            NSObject.Send(RunLoopClass, CurrentRunLoopSelector), CFRunLoop.CommonModes);
        return link;
    }

    /// <summary>Ends the calls and lets go of the target.</summary>
    public static void Stop(IntPtr link) => NSObject.Send(link, InvalidateSelector);

    /// <summary>When the frame before it was shown, in seconds since the system started.</summary>
    public static double TimestampOf(IntPtr link) => NSObject.SendForDouble(link, TimestampSelector);

    /// <summary>When the frame being made is shown, in seconds since the system started.</summary>
    public static double TargetTimestampOf(IntPtr link) => NSObject.SendForDouble(link, TargetTimestampSelector);
}
