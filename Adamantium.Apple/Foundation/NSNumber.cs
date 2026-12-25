using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>Makes an NSNumber, as which an Objective-C collection holds a number.</summary>
public static unsafe class NSNumber
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSNumber");
    private static readonly IntPtr NumberWithIntegerSelector = ObjCRuntime.RegisterSelector("numberWithInteger:");

    /// <summary>The number as an object; autoreleased.</summary>
    public static IntPtr Create(nint value) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr>)ObjCRuntime.MessageSend)(Class, NumberWithIntegerSelector,
            value);
}
