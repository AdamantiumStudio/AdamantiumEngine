using System;
using System.Runtime.InteropServices;

namespace Adamantium.Apple.Foundation;

/// <summary>What Core Foundation is told of a source the application signals itself.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct CFRunLoopSourceContext
{
    public nint Version;
    public IntPtr Info;
    public IntPtr Retain;
    public IntPtr Release;
    public IntPtr CopyDescription;
    public IntPtr Equal;
    public IntPtr Hash;
    public IntPtr Schedule;
    public IntPtr Cancel;
    public delegate* unmanaged<IntPtr, void> Perform;
}
