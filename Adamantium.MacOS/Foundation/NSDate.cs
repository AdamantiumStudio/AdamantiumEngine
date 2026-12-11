using System;
using Adamantium.MacOS.ObjectiveC;

namespace Adamantium.MacOS.Foundation;

/// <summary>The dates an event loop waits until.</summary>
public static class NSDate
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSDate");
    private static readonly IntPtr DistantFutureSelector = ObjCRuntime.RegisterSelector("distantFuture");
    private static readonly IntPtr DistantPastSelector = ObjCRuntime.RegisterSelector("distantPast");

    /// <summary>A date that never comes: wait until an event arrives.</summary>
    public static IntPtr DistantFuture => NSObject.Send(Class, DistantFutureSelector);

    /// <summary>A date already gone: take an event only if one is waiting.</summary>
    public static IntPtr DistantPast => NSObject.Send(Class, DistantPastSelector);

    private static readonly IntPtr SinceNowSelector = ObjCRuntime.RegisterSelector("dateWithTimeIntervalSinceNow:");

    /// <summary>The date <paramref name="seconds"/> from now: wait for an event no longer than that.</summary>
    public static unsafe IntPtr SinceNow(double seconds) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, IntPtr>)ObjCRuntime.MessageSend)(Class, SinceNowSelector, seconds);
}
