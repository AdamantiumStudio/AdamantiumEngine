using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>Makes and reads an NSDictionary whose keys are strings.</summary>
public static unsafe class NSDictionary
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSDictionary");
    private static readonly IntPtr ObjectForKeySelector = ObjCRuntime.RegisterSelector("objectForKey:");
    private static readonly IntPtr DictionaryWithObjectsSelector =
        ObjCRuntime.RegisterSelector("dictionaryWithObjects:forKeys:");

    /// <summary>A dictionary of <paramref name="values"/>, which it retains, each under the key of the same place;
    /// autoreleased.</summary>
    public static IntPtr Create(ReadOnlySpan<string> keys, ReadOnlySpan<IntPtr> values)
    {
        var nsKeys = new IntPtr[keys.Length];
        for (var index = 0; index < nsKeys.Length; index++)
        {
            nsKeys[index] = NSObject.Autorelease(NSString.Create(keys[index]));
        }

        return ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(Class,
            DictionaryWithObjectsSelector, NSArray.Create(values), NSArray.Create(nsKeys));
    }

    /// <summary>The value of <paramref name="key"/>, owned by the dictionary; null for a null dictionary and a key it
    /// does not have.</summary>
    public static IntPtr ValueOf(IntPtr dictionary, string key)
    {
        var nsKey = NSString.Create(key);
        var value = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(dictionary,
            ObjectForKeySelector, nsKey);
        NSObject.Release(nsKey);
        return value;
    }
}
