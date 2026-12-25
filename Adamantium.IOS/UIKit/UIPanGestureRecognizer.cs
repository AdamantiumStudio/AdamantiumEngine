using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds a pan: of fingers on the display, or of a wheel or a trackpad that scrolls.</summary>
public static unsafe class UIPanGestureRecognizer
{
    private static readonly IntPtr SetScrollTypesSelector = ObjCRuntime.RegisterSelector("setAllowedScrollTypesMask:");
    private static readonly IntPtr TranslationSelector = ObjCRuntime.RegisterSelector("translationInView:");
    private static readonly IntPtr SetTranslationSelector = ObjCRuntime.RegisterSelector("setTranslation:inView:");
    private static readonly IntPtr VelocitySelector = ObjCRuntime.RegisterSelector("velocityInView:");

    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIPanGestureRecognizer");

    /// <summary>Has what scrolls count as a pan; none of it does unless told to.</summary>
    public static void SetScrollTypes(IntPtr recognizer, UIScrollTypeMask types) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nint, void>)ObjCRuntime.MessageSend)(recognizer, SetScrollTypesSelector,
            (nint)types);

    /// <summary>How far it went on <paramref name="view"/> since it began, in points.</summary>
    public static CGPoint TranslationIn(IntPtr recognizer, IntPtr view) =>
        SendForPoint(recognizer, TranslationSelector, view);

    /// <summary>How far it went on <paramref name="view"/> since this was last asked, in points. UIKit forgets with it
    /// how fast the pan goes (<see cref="VelocityIn"/>).</summary>
    public static CGPoint TakeTranslation(IntPtr recognizer, IntPtr view)
    {
        var translation = SendForPoint(recognizer, TranslationSelector, view);
        ((delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr, void>)ObjCRuntime.MessageSend)(recognizer,
            SetTranslationSelector, default, view);
        return translation;
    }

    /// <summary>How fast it goes on <paramref name="view"/>, in points a second.</summary>
    public static CGPoint VelocityIn(IntPtr recognizer, IntPtr view) =>
        SendForPoint(recognizer, VelocitySelector, view);

    private static CGPoint SendForPoint(IntPtr recognizer, IntPtr selector, IntPtr view) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGPoint>)ObjCRuntime.MessageSend)(recognizer, selector, view);
}
