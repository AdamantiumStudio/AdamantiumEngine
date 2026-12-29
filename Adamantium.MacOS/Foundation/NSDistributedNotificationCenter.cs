using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.MacOS.Foundation;

/// <summary>The notifications other applications and the system post to every application of the Mac.</summary>
public static unsafe class NSDistributedNotificationCenter
{
    private const nuint DeliverImmediately = 4;

    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSDistributedNotificationCenter");
    private static readonly IntPtr DefaultCenterSelector = ObjCRuntime.RegisterSelector("defaultCenter");
    private static readonly IntPtr AddObserverSelector =
        ObjCRuntime.RegisterSelector("addObserver:selector:name:object:suspensionBehavior:");

    /// <summary>Sends <paramref name="selector"/> to <paramref name="observer"/>, which is not retained, at every
    /// notification of <paramref name="name"/>, on the main thread, while the application is not the active one too.
    /// </summary>
    public static void AddObserver(IntPtr observer, string selector, string name)
    {
        var text = NSString.Create(name);
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, nuint, void>)ObjCRuntime.MessageSend)(
            NSObject.Send(Class, DefaultCenterSelector), AddObserverSelector, observer,
            ObjCRuntime.RegisterSelector(selector), text, IntPtr.Zero, DeliverImmediately);
        NSObject.Release(text);
    }
}
