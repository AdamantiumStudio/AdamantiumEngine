using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>The clipboard: a list of items, each a dictionary of data by type. Reading what another application put
/// there has the system ask the user.</summary>
public static unsafe class UIPasteboard
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPasteboard");
    private static readonly IntPtr GeneralSelector = ObjCRuntime.RegisterSelector("generalPasteboard");
    private static readonly IntPtr SetItemsSelector = ObjCRuntime.RegisterSelector("setItems:");
    private static readonly IntPtr ContainsInItemsSelector =
        ObjCRuntime.RegisterSelector("containsPasteboardTypes:inItemSet:");
    private static readonly IntPtr DataOfItemsSelector =
        ObjCRuntime.RegisterSelector("dataForPasteboardType:inItemSet:");

    /// <summary>The clipboard all applications have in common; the system's, not retained.</summary>
    public static IntPtr General => NSObject.Send(Class, GeneralSelector);

    /// <summary>Puts <paramref name="items"/>, dictionaries of data by type, in place of what was there.</summary>
    public static void Write(IntPtr pasteboard, ReadOnlySpan<IntPtr> items) =>
        NSObject.Send(pasteboard, SetItemsSelector, NSArray.Create(items));

    /// <summary>Whether an item has data of a type; asks the user nothing.</summary>
    public static bool Contains(IntPtr pasteboard, string type)
    {
        var types = NSArray.Create([NSObject.Autorelease(NSString.Create(type))]);
        return ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, byte>)ObjCRuntime.MessageSend)(pasteboard,
            ContainsInItemsSelector, types, IntPtr.Zero) != 0;
    }

    /// <summary>The data of a type, of every item that has it.</summary>
    public static byte[][] DataOf(IntPtr pasteboard, string type)
    {
        var nsType = NSObject.Autorelease(NSString.Create(type));
        var data = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(pasteboard,
            DataOfItemsSelector, nsType, IntPtr.Zero);
        var all = new byte[NSArray.CountOf(data)][];
        for (var index = 0; index < all.Length; index++)
        {
            all[index] = NSData.ToManaged(NSArray.ObjectAt(data, index));
        }

        return all;
    }
}
