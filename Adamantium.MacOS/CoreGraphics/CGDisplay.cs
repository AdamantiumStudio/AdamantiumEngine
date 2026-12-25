using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;

namespace Adamantium.MacOS.CoreGraphics;

/// <summary>What tells the Mac's displays apart, and the pixels they have.</summary>
public static class CGDisplay
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // kDisplayModeNativeFlag of IOKit: the mode has the display's own pixels.
    private const uint NativeFlag = 0x02000000;

    /// <summary>CGDisplayVendorNumber.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGDisplayVendorNumber")]
    public static extern uint GetVendor(uint display);

    /// <summary>CGDisplayModelNumber.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGDisplayModelNumber")]
    public static extern uint GetModel(uint display);

    /// <summary>CGDisplaySerialNumber.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGDisplaySerialNumber")]
    public static extern uint GetSerialNumber(uint display);

    /// <summary>How many pixels the display itself has along its longer side; 0 when no mode of it says.</summary>
    public static int LongerSideOf(uint display)
    {
        var modes = CGDisplayCopyAllDisplayModes(display, IntPtr.Zero);
        if (modes == IntPtr.Zero)
            return 0;

        nuint longest = 0;
        for (nint i = 0, count = CFArrayGetCount(modes); i < count; i++)
        {
            var mode = CFArrayGetValueAtIndex(modes, i);
            if ((CGDisplayModeGetIOFlags(mode) & NativeFlag) != 0)
                longest = Math.Max(longest,
                    Math.Max(CGDisplayModeGetPixelWidth(mode), CGDisplayModeGetPixelHeight(mode)));
        }

        CoreGraphicsInterop.Release(modes);
        return (int)longest;
    }

    [DllImport(CoreGraphics)]
    private static extern IntPtr CGDisplayCopyAllDisplayModes(uint display, IntPtr options);

    [DllImport(CoreGraphics)]
    private static extern uint CGDisplayModeGetIOFlags(IntPtr mode);

    [DllImport(CoreGraphics)]
    private static extern nuint CGDisplayModeGetPixelWidth(IntPtr mode);

    [DllImport(CoreGraphics)]
    private static extern nuint CGDisplayModeGetPixelHeight(IntPtr mode);

    [DllImport(CoreFoundation)]
    private static extern nint CFArrayGetCount(IntPtr array);

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
}
