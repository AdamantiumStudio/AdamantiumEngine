using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Adamantium.MacOS.IOKit;

/// <summary>Input Monitoring: the user's permission to read a device that can type as a keyboard does - an Xbox Elite
/// among them - past the frameworks made for it.</summary>
public static class HidAccess
{
    private const string IOKitFramework = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string SettingsPage = "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent";

    // kIOHIDRequestTypeListenEvent, and kIOHIDAccessTypeGranted and Denied.
    private const uint Listen = 1;
    private const uint Granted = 0;
    private const uint Denied = 1;

    public static bool IsGranted => IOHIDCheckAccess(Listen) == Granted;

    /// <summary>Has the system ask the user; once they refused it asks no more, and its settings are opened
    /// instead.</summary>
    public static void Request()
    {
        if (IOHIDCheckAccess(Listen) == Denied)
            Process.Start("/usr/bin/open", SettingsPage)?.Dispose();
        else
            IOHIDRequestAccess(Listen);
    }

    [DllImport(IOKitFramework)]
    private static extern uint IOHIDCheckAccess(uint request);

    [DllImport(IOKitFramework)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool IOHIDRequestAccess(uint request);
}
