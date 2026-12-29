using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What an application tells and asks the assistive technologies, VoiceOver and Switch Control. Main thread
/// only.</summary>
public static unsafe class UIAccessibility
{
    private static readonly IntPtr TraitsSelector = ObjCRuntime.RegisterSelector("accessibilityTraits");

    /// <summary>Whether VoiceOver or Switch Control is on: the two that wait to be told of changes.</summary>
    public static bool IsAssistiveTechnologyOn =>
        UIAccessibilityIsVoiceOverRunning() != 0 || UIAccessibilityIsSwitchControlRunning() != 0;

    /// <summary>Tells of <paramref name="notification"/> with <paramref name="argument"/>, an element or a string or
    /// null.</summary>
    public static void Post(UIAccessibilityNotification notification, IntPtr argument) =>
        UIAccessibilityPostNotification((uint)notification, argument);

    /// <summary>The same with a string.</summary>
    public static void Post(UIAccessibilityNotification notification, string argument)
    {
        var told = NSString.Create(argument);
        Post(notification, told);
        NSObject.Release(told);
    }

    /// <summary>A part of <paramref name="view"/> as an element tells where it is, on the display.</summary>
    public static CGRect ConvertToScreen(IntPtr view, CGRect part) =>
        UIAccessibilityConvertFrameToScreenCoordinates(part, view);

    /// <summary>What <paramref name="element"/>, a view too, tells that it is.</summary>
    public static UIAccessibilityTraits TraitsOf(IntPtr element) => (UIAccessibilityTraits)
        ((delegate* unmanaged<IntPtr, IntPtr, ulong>)ObjCRuntime.MessageSend)(element, TraitsSelector);

    [DllImport(UIKitFramework.Path)]
    private static extern byte UIAccessibilityIsVoiceOverRunning();

    [DllImport(UIKitFramework.Path)]
    private static extern byte UIAccessibilityIsSwitchControlRunning();

    [DllImport(UIKitFramework.Path)]
    private static extern void UIAccessibilityPostNotification(uint notification, IntPtr argument);

    [DllImport(UIKitFramework.Path)]
    private static extern CGRect UIAccessibilityConvertFrameToScreenCoordinates(CGRect rectangle, IntPtr view);
}
