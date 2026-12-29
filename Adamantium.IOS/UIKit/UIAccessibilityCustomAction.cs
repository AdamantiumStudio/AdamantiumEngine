using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What else can be done with an element than activating it, offered by name.</summary>
public static unsafe class UIAccessibilityCustomAction
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIAccessibilityCustomAction");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithName:target:selector:");

    /// <summary>An action called <paramref name="name"/> that sends <paramref name="selector"/>, a method giving
    /// whether it was done, to <paramref name="target"/>, which it does not retain; autoreleased.</summary>
    public static IntPtr Create(string name, IntPtr target, IntPtr selector)
    {
        var nsName = NSString.Create(name);
        var action = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
            NSObject.Alloc(Class), InitSelector, nsName, target, selector);
        NSObject.Release(nsName);
        return NSObject.Autorelease(action);
    }
}
