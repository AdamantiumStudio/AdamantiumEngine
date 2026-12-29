using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What the application switcher shows a scene as: there from the scene's opening until the user closes it,
/// while the scene itself may come and go.</summary>
public static class UISceneSession
{
    private static readonly IntPtr IdentifierSelector = ObjCRuntime.RegisterSelector("persistentIdentifier");

    /// <summary>What tells the session from the application's others, the same after the application starts again.
    /// </summary>
    public static string IdentifierOf(IntPtr session) =>
        NSString.ToManaged(NSObject.Send(session, IdentifierSelector));
}
