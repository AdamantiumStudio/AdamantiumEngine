using System;
using System.Runtime.InteropServices;

namespace Adamantium.Apple.ObjectiveC;

/// <summary>Whom a message is for, and the class whose method answers it (objc_super): sent by
/// <see cref="ObjCRuntime.MessageSendSuper"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ObjCSuper
{
    public IntPtr Receiver;
    public IntPtr Superclass;
}
