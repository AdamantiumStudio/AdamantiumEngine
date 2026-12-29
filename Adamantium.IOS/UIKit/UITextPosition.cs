using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A place in the text a responder gives UIKit: how many characters are before it, in UTF-16 units.</summary>
public static class UITextPosition
{
    private const string Offset = "adamantiumOffset";

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumTextPosition", nameof(UITextPosition))
        .AddInteger(Offset)
        .Register();

    /// <summary>The place after <paramref name="offset"/> characters, autoreleased.</summary>
    public static IntPtr Create(nint offset)
    {
        var position = NSObject.New(Class);
        ObjCInteger.Set(position, Offset, offset);
        return NSObject.Autorelease(position);
    }

    /// <summary>How many characters are before a place made by <see cref="Create"/>; 0 for a null one, as null objects
    /// answer in Objective-C.</summary>
    public static nint OffsetOf(IntPtr position) =>
        position == IntPtr.Zero ? 0 : ObjCInteger.Get(position, Offset);
}
