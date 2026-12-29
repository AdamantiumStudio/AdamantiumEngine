using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>Makes an NSNumber, as which an Objective-C collection holds a number.</summary>
public static unsafe class NSNumber
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSNumber");
    private static readonly IntPtr NumberWithIntegerSelector = ObjCRuntime.RegisterSelector("numberWithInteger:");

    private static readonly IntPtr NumberWithDoubleSelector = ObjCRuntime.RegisterSelector("numberWithDouble:");
    private static readonly IntPtr IntegerSelector = ObjCRuntime.RegisterSelector("integerValue");

    /// <inheritdoc cref="Create(nint)"/>
    public static IntPtr Create(double value) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, IntPtr>)ObjCRuntime.MessageSend)(Class, NumberWithDoubleSelector,
            value);

    /// <summary>The integer an NSNumber holds; 0 for a null one.</summary>
    public static nint ToInteger(IntPtr number) => NSObject.SendForInteger(number, IntegerSelector);

    /// <summary>The number as an object; autoreleased.</summary>
    public static IntPtr Create(nint value) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr>)ObjCRuntime.MessageSend)(Class, NumberWithIntegerSelector,
            value);
}
