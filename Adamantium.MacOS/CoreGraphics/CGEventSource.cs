using System.Runtime.InteropServices;

namespace Adamantium.MacOS.CoreGraphics;

/// <summary>The keyboard's state as the Mac holds it, outside of any event.</summary>
public static class CGEventSource
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>CGEventSourceKeyState: whether a key, by its hardware code, is down; <paramref name="state"/> 1 is the
    /// hardware's.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGEventSourceKeyState")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool IsKeyDown(int state, ushort keyCode);

    /// <summary>CGEventSourceFlagsState: the modifiers held and locked.</summary>
    [DllImport(CoreGraphics, EntryPoint = "CGEventSourceFlagsState")]
    public static extern ulong ReadModifierFlags(int state);
}
