using System.Runtime.InteropServices;

namespace Adamantium.MacOS.CoreGraphics;

/// <summary>What tells the Mac's displays apart.</summary>
public static class CGDisplay
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>CGDisplayVendorNumber.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGDisplayVendorNumber")]
    public static extern uint GetVendor(uint display);

    /// <summary>CGDisplayModelNumber.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGDisplayModelNumber")]
    public static extern uint GetModel(uint display);

    /// <summary>CGDisplaySerialNumber.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGDisplaySerialNumber")]
    public static extern uint GetSerialNumber(uint display);
}
