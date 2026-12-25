using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;

namespace Adamantium.MacOS.CoreGraphics;

/// <summary>The Mac's mouse cursor: where it is put, and whether the mouse moves it.</summary>
public static class CGMouseCursor
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>CGWarpMouseCursorPosition: the cursor put at a point from the top left corner of the main display, with
    /// no event of it.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGWarpMouseCursorPosition")]
    public static extern int Warp(CGPoint position);

    /// <summary>CGAssociateMouseAndMouseCursorPosition: whether the cursor goes with the mouse; off, the mouse still
    /// says how far it moves.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGAssociateMouseAndMouseCursorPosition")]
    public static extern int AssociateWithMouse([MarshalAs(UnmanagedType.Bool)] bool connected);
}
