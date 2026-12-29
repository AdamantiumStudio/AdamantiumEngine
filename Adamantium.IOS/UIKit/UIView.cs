using System;
using System.Runtime.Versioning;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A view: measured in points from its top left corner, shown by a layer of its own.</summary>
public static unsafe class UIView
{
    private const nint LightStyle = 1;
    private const nint DarkStyle = 2;

    internal static readonly IntPtr Class = UIKitFramework.GetClass("UIView");

    private static readonly IntPtr InitWithFrameSelector = ObjCRuntime.RegisterSelector("initWithFrame:");
    private static readonly IntPtr LayerSelector = ObjCRuntime.RegisterSelector("layer");
    private static readonly IntPtr BoundsSelector = ObjCRuntime.RegisterSelector("bounds");
    private static readonly IntPtr FrameSelector = ObjCRuntime.RegisterSelector("frame");
    private static readonly IntPtr SetFrameSelector = ObjCRuntime.RegisterSelector("setFrame:");
    private static readonly IntPtr WindowSelector = ObjCRuntime.RegisterSelector("window");
    private static readonly IntPtr AddSubviewSelector = ObjCRuntime.RegisterSelector("addSubview:");
    private static readonly IntPtr AddGestureRecognizerSelector = ObjCRuntime.RegisterSelector("addGestureRecognizer:");
    private static readonly IntPtr AddInteractionSelector = ObjCRuntime.RegisterSelector("addInteraction:");
    private static readonly IntPtr SafeAreaInsetsSelector = ObjCRuntime.RegisterSelector("safeAreaInsets");
    private static readonly IntPtr InsetsForRegionSelector =
        ObjCRuntime.RegisterSelector("edgeInsetsForLayoutRegion:");
    private static readonly IntPtr SetNeedsLayoutSelector = ObjCRuntime.RegisterSelector("setNeedsLayout");
    private static readonly IntPtr SetContentScaleSelector = ObjCRuntime.RegisterSelector("setContentScaleFactor:");
    private static readonly IntPtr SetMultipleTouchSelector =
        ObjCRuntime.RegisterSelector("setMultipleTouchEnabled:");
    private static readonly IntPtr SetInteractionSelector = ObjCRuntime.RegisterSelector("setUserInteractionEnabled:");
    private static readonly IntPtr SetBackgroundColorSelector = ObjCRuntime.RegisterSelector("setBackgroundColor:");
    private static readonly IntPtr SetAlphaSelector = ObjCRuntime.RegisterSelector("setAlpha:");
    private static readonly IntPtr SetStyleSelector = ObjCRuntime.RegisterSelector("setOverrideUserInterfaceStyle:");
    private static readonly IntPtr SetClipsSelector = ObjCRuntime.RegisterSelector("setClipsToBounds:");
    private static readonly IntPtr BeginAnimationsSelector = ObjCRuntime.RegisterSelector("beginAnimations:context:");
    private static readonly IntPtr SetAnimationDurationSelector =
        ObjCRuntime.RegisterSelector("setAnimationDuration:");
    private static readonly IntPtr SetAnimationCurveSelector = ObjCRuntime.RegisterSelector("setAnimationCurve:");
    private static readonly IntPtr SetAnimationFromCurrentSelector =
        ObjCRuntime.RegisterSelector("setAnimationBeginsFromCurrentState:");
    private static readonly IntPtr CommitAnimationsSelector = ObjCRuntime.RegisterSelector("commitAnimations");
    private static readonly IntPtr ConvertRectFromSelector =
        ObjCRuntime.RegisterSelector("convertRect:fromCoordinateSpace:");
    private static readonly IntPtr SnapshotSelector =
        ObjCRuntime.RegisterSelector("resizableSnapshotViewFromRect:afterScreenUpdates:withCapInsets:");

    /// <summary>A new view of <paramref name="viewClass"/> (UIView or a subclass) with <paramref name="frame"/>, owned
    /// by the caller.</summary>
    public static IntPtr Create(IntPtr viewClass, CGRect frame) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(viewClass),
            InitWithFrameSelector, frame);

    /// <summary>The layer that shows the view: of the class its class answers to layerClass with.</summary>
    public static IntPtr LayerOf(IntPtr view) => NSObject.Send(view, LayerSelector);

    /// <summary>The view's own rectangle.</summary>
    public static CGRect BoundsOf(IntPtr view) => SendForRectangle(view, BoundsSelector);

    /// <summary>Where the view is in the one it is on.</summary>
    public static CGRect FrameOf(IntPtr view) => SendForRectangle(view, FrameSelector);

    /// <summary>Places the view in the one it is on.</summary>
    public static void SetFrame(IntPtr view, CGRect frame) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, void>)ObjCRuntime.MessageSend)(view, SetFrameSelector, frame);

    /// <summary>Moves the view to <paramref name="frame"/> in <paramref name="seconds"/>, from where it shows now, along
    /// <paramref name="curve"/> (UIViewAnimationCurve, the keyboard's own among them).</summary>
    public static void AnimateFrame(IntPtr view, CGRect frame, double seconds, nint curve)
    {
        // Not animateWithDuration:, which would want a block made for each call.
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(Class,
            BeginAnimationsSelector, IntPtr.Zero, IntPtr.Zero);
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(Class,
            SetAnimationDurationSelector, seconds);
        ((delegate* unmanaged<IntPtr, IntPtr, nint, void>)ObjCRuntime.MessageSend)(Class, SetAnimationCurveSelector,
            curve);
        NSObject.Send(Class, SetAnimationFromCurrentSelector, true);
        SetFrame(view, frame);
        NSObject.Send(Class, CommitAnimationsSelector);
    }

    /// <summary>Has the view show nothing of what is on it outside its own rectangle.</summary>
    public static void SetClipsToBounds(IntPtr view, bool clips) => NSObject.Send(view, SetClipsSelector, clips);

    /// <summary>The window the view is in; null for one in none.</summary>
    public static IntPtr WindowOf(IntPtr view) => NSObject.Send(view, WindowSelector);

    /// <summary>Puts <paramref name="subview"/>, which the view retains, on top of what is on it.</summary>
    public static void AddSubview(IntPtr view, IntPtr subview) => NSObject.Send(view, AddSubviewSelector, subview);

    /// <summary>Has <paramref name="recognizer"/> (<see cref="UIGestureRecognizer"/>), which the view retains, look for
    /// its gesture on the view.</summary>
    public static void AddGestureRecognizer(IntPtr view, IntPtr recognizer) =>
        NSObject.Send(view, AddGestureRecognizerSelector, recognizer);

    /// <summary>Adds an interaction (<see cref="UIPointerInteraction"/>), which the view retains.</summary>
    public static void AddInteraction(IntPtr view, IntPtr interaction) =>
        NSObject.Send(view, AddInteractionSelector, interaction);

    /// <summary>How far in from its edges the view is clear of the system's own: the status bar, the window's buttons,
    /// the line that leads home.</summary>
    public static UIEdgeInsets SafeAreaInsetsOf(IntPtr view) =>
        ((delegate* unmanaged<IntPtr, IntPtr, UIEdgeInsets>)ObjCRuntime.MessageSend)(view, SafeAreaInsetsSelector);

    /// <summary>How far in from its edges <paramref name="region"/> of the view lies, one of
    /// <see cref="UIViewLayoutRegion"/>.</summary>
    [SupportedOSPlatform("ios26.0")]
    public static UIEdgeInsets InsetsOf(IntPtr view, IntPtr region) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, UIEdgeInsets>)ObjCRuntime.MessageSend)(view,
            InsetsForRegionSelector, region);

    /// <summary>Has the view laid out again (layoutSubviews) before the next frame.</summary>
    public static void SetNeedsLayout(IntPtr view) => NSObject.Send(view, SetNeedsLayoutSelector);

    /// <summary>Sets the pixels per point the view draws at.</summary>
    public static void SetContentScale(IntPtr view, double scale) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(view, SetContentScaleSelector,
            scale);

    /// <summary>Has the view told of every finger, not of the first alone.</summary>
    public static void TakeManyTouches(IntPtr view) => NSObject.Send(view, SetMultipleTouchSelector, true);

    /// <summary>Has the fingers on the view go to what is under it, or no longer.</summary>
    public static void SetIgnoresTouches(IntPtr view, bool ignores) =>
        NSObject.Send(view, SetInteractionSelector, !ignores);

    /// <summary>Has what is under the view seen through it: 1 for not at all, 0 for a view that is not seen.</summary>
    public static void SetAlpha(IntPtr view, double alpha) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(view, SetAlphaSelector, alpha);

    /// <summary>Fills the view with a color (<see cref="UIColor"/>).</summary>
    public static void SetBackgroundColor(IntPtr view, IntPtr color) =>
        NSObject.Send(view, SetBackgroundColorSelector, color);

    /// <summary>Has what UIKit shows on the view and around it, as the status bar, suit a dark background or a light
    /// one, whatever the system's own appearance.</summary>
    public static void SetDark(IntPtr view, bool isDark) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nint, void>)ObjCRuntime.MessageSend)(view, SetStyleSelector,
            isDark ? DarkStyle : LightStyle);

    /// <summary>A rectangle of <paramref name="screen"/> as the view measures.</summary>
    public static CGRect ConvertFromScreen(IntPtr view, CGRect rectangle, IntPtr screen) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, IntPtr, CGRect>)ObjCRuntime.MessageSend)(view,
            ConvertRectFromSelector, rectangle, screen);

    /// <summary>A view that shows <paramref name="part"/> of this one as the display does now, autoreleased; null where
    /// it cannot be taken.</summary>
    public static IntPtr CreateSnapshot(IntPtr view, CGRect part) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, byte, UIEdgeInsets, IntPtr>)ObjCRuntime.MessageSend)(view,
            SnapshotSelector, part, 0, default);

    private static CGRect SendForRectangle(IntPtr view, IntPtr selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect>)ObjCRuntime.MessageSend)(view, selector);
}
