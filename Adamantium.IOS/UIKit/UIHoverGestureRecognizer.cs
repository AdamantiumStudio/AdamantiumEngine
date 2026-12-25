using System;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds a pointer moving over a view with no button held, or a pencil held close above it.</summary>
public static class UIHoverGestureRecognizer
{
    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIHoverGestureRecognizer");
}
