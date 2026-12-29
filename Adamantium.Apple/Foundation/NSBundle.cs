using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>What the application is packed with.</summary>
public static unsafe class NSBundle
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSBundle");
    private static readonly IntPtr MainSelector = ObjCRuntime.RegisterSelector("mainBundle");
    private static readonly IntPtr InfoSelector = ObjCRuntime.RegisterSelector("objectForInfoDictionaryKey:");

    /// <summary>The strings the application's Info.plist lists under <paramref name="key"/>; none without it.</summary>
    public static string[] ListOf(string key)
    {
        var name = NSString.Create(key);
        try
        {
            return NSArray.ToStrings(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
                NSObject.Send(Class, MainSelector), InfoSelector, name));
        }
        finally
        {
            NSObject.Release(name);
        }
    }
}
