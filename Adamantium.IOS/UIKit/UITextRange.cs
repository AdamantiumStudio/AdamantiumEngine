using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A run of the text a responder gives UIKit, between two places (<see cref="UITextPosition"/>).</summary>
public static unsafe class UITextRange
{
    private const string Location = "adamantiumLocation";
    private const string Length = "adamantiumLength";

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumTextRange", nameof(UITextRange))
        .AddInteger(Location)
        .AddInteger(Length)
        .AddMethod("start", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetStart, "@@:")
        .AddMethod("end", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr>)&GetEnd, "@@:")
        .AddMethod("isEmpty", (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, byte>)&IsEmpty, "B@:")
        .Register();

    /// <summary>A range autoreleased; null for one that is none.</summary>
    public static IntPtr Create(NSRange range)
    {
        if (!range.IsFound)
        {
            return IntPtr.Zero;
        }

        var textRange = NSObject.New(Class);
        ObjCInteger.Set(textRange, Location, range.Location);
        ObjCInteger.Set(textRange, Length, range.Length);
        return NSObject.Autorelease(textRange);
    }

    /// <summary>The characters of a range made by <see cref="Create"/>; none for a null one.</summary>
    public static NSRange RangeOf(IntPtr textRange) => textRange == IntPtr.Zero
        ? NSRange.None
        : new NSRange(ObjCInteger.Get(textRange, Location), ObjCInteger.Get(textRange, Length));

    [UnmanagedCallersOnly]
    private static IntPtr GetStart(IntPtr self, IntPtr selector) => UITextPosition.Create(RangeOf(self).Location);

    [UnmanagedCallersOnly]
    private static IntPtr GetEnd(IntPtr self, IntPtr selector) => UITextPosition.Create(RangeOf(self).End);

    [UnmanagedCallersOnly]
    private static byte IsEmpty(IntPtr self, IntPtr selector) => RangeOf(self).Length == 0 ? (byte)1 : (byte)0;
}
