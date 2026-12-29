using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A button held down: the same object until it is let go.</summary>
public static class UIPress
{
    private static readonly IntPtr KeySelector = ObjCRuntime.RegisterSelector("key");

    /// <summary>The key pressed (<see cref="UIKey"/>), owned by the press; null for a button that is no key.</summary>
    public static IntPtr KeyOf(IntPtr press) => NSObject.Send(press, KeySelector);
}
