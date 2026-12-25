using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>What a notification tells.</summary>
public static class NSNotification
{
    private static readonly IntPtr ObjectSelector = ObjCRuntime.RegisterSelector("object");
    private static readonly IntPtr UserInfoSelector = ObjCRuntime.RegisterSelector("userInfo");

    /// <summary>What the notification is about.</summary>
    public static IntPtr ObjectOf(IntPtr notification) => NSObject.Send(notification, ObjectSelector);

    /// <summary>What it says of it, an NSDictionary; null for nothing.</summary>
    public static IntPtr UserInfoOf(IntPtr notification) => NSObject.Send(notification, UserInfoSelector);
}
