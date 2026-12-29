using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.MacOS.AppKit;

/// <summary>AppKit, whose classes the Objective-C runtime knows only once it is loaded.</summary>
internal static class AppKitFramework
{
    /// <summary>The loaded library, for the constants it exports.</summary>
    internal static readonly IntPtr Library =
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");

    /// <summary>The class <paramref name="name"/> of AppKit.</summary>
    internal static IntPtr GetClass(string name)
    {
        GC.KeepAlive(Library);
        return ObjCFrameworks.GetClass(name);
    }
}
