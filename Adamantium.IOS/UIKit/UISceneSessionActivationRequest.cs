using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What <see cref="UIApplication.ActivateScene"/> is asked for; made autoreleased.</summary>
public static unsafe class UISceneSessionActivationRequest
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UISceneSessionActivationRequest");
    private static readonly IntPtr RequestSelector = ObjCRuntime.RegisterSelector("request");
    private static readonly IntPtr RequestWithSessionSelector = ObjCRuntime.RegisterSelector("requestWithSession:");

    /// <summary>For a scene of a new session.</summary>
    public static IntPtr CreateForNewSession() => NSObject.Send(Class, RequestSelector);

    /// <summary>For the scene of <paramref name="session"/>, there already or not.</summary>
    public static IntPtr CreateFor(IntPtr session) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(Class,
            RequestWithSessionSelector, session);
}
