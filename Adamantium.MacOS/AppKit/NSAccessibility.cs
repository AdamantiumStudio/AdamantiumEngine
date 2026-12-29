using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.MacOS.AppKit;

/// <summary>What an application tells the Mac's accessibility - VoiceOver, Zoom, Voice Control - of what changed in its
/// elements: AppKit's notifications by their names. Main thread only.</summary>
public static unsafe class NSAccessibility
{
    /// <summary>Another element has the keyboard.</summary>
    public const string FocusedElementChanged = "AXFocusedUIElementChanged";

    /// <summary>An element's value changed.</summary>
    public const string ValueChanged = "AXValueChanged";

    /// <summary>An element's name changed.</summary>
    public const string TitleChanged = "AXTitleChanged";

    /// <summary>Which of a container's children are selected changed.</summary>
    public const string SelectedChildrenChanged = "AXSelectedChildrenChanged";

    /// <summary>What is selected of an element's text changed.</summary>
    public const string SelectedTextChanged = "AXSelectedTextChanged";

    /// <summary>A row of an outline opened.</summary>
    public const string RowExpanded = "AXRowExpanded";

    /// <summary>A row of an outline shut.</summary>
    public const string RowCollapsed = "AXRowCollapsed";

    /// <summary>A menu opened.</summary>
    public const string MenuOpened = "AXMenuOpened";

    /// <summary>A menu shut.</summary>
    public const string MenuClosed = "AXMenuClosed";

    /// <summary>The elements of a window were laid out anew: some came, some went.</summary>
    public const string LayoutChanged = "AXLayoutChanged";

    /// <summary>An element went.</summary>
    public const string ElementDestroyed = "AXUIElementDestroyed";

    // Looked up, not imported: an application for an iPad carries this library along, and the .NET SDK links every
    // framework an import names, which iPadOS has not got.
    private static readonly IntPtr PostNotificationFunction =
        NativeLibrary.GetExport(AppKitFramework.Library, "NSAccessibilityPostNotification");
    private static readonly IntPtr ZoomEnabledFunction = NativeLibrary.GetExport(
        NativeLibrary.Load("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices"),
        "UAZoomEnabled");

    private static readonly IntPtr WorkspaceClass = GetWorkspaceClass();
    private static readonly IntPtr SharedWorkspaceSelector = ObjCRuntime.RegisterSelector("sharedWorkspace");
    private static readonly IntPtr VoiceOverEnabledSelector = ObjCRuntime.RegisterSelector("isVoiceOverEnabled");
    private static readonly IntPtr SwitchControlEnabledSelector =
        ObjCRuntime.RegisterSelector("isSwitchControlEnabled");

    /// <summary>Whether VoiceOver, Zoom or Switch Control is on now - what waits to be told of changes before it asks.
    /// Any thread.</summary>
    public static bool IsAssistiveTechnologyOn
    {
        get
        {
            if (ZoomEnabled())
                return true;

            if (WorkspaceClass == IntPtr.Zero)
                return false;

            var workspace = NSObject.Send(WorkspaceClass, SharedWorkspaceSelector);
            return NSObject.SendForBoolean(workspace, VoiceOverEnabledSelector) ||
                   NSObject.SendForBoolean(workspace, SwitchControlEnabledSelector);
        }
    }

    private static IntPtr GetWorkspaceClass()
    {
        GC.KeepAlive(AppKitFramework.Library);
        return ObjCRuntime.GetClass("NSWorkspace");
    }

    /// <summary>Tells the Mac's accessibility <paramref name="notification"/> of <paramref name="element"/>.</summary>
    public static void PostNotification(IntPtr element, string notification)
    {
        if (element == IntPtr.Zero || string.IsNullOrEmpty(notification))
            return;

        var name = NSString.Create(notification);
        try
        {
            Post(element, name);
        }
        finally
        {
            NSObject.Release(name);
        }
    }

    private static void Post(IntPtr element, IntPtr notification) =>
        ((delegate* unmanaged<IntPtr, IntPtr, void>)PostNotificationFunction)(element, notification);

    private static bool ZoomEnabled() => ((delegate* unmanaged<byte>)ZoomEnabledFunction)() != 0;
}
