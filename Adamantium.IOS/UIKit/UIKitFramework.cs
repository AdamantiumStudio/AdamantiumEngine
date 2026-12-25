using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>UIKit, whose classes the Objective-C runtime knows only once it is loaded.</summary>
internal static class UIKitFramework
{
    internal const string Path = "/System/Library/Frameworks/UIKit.framework/UIKit";

    private static readonly IntPtr Library = NativeLibrary.Load(Path);

    /// <summary>The class <paramref name="name"/> of UIKit.</summary>
    internal static IntPtr GetClass(string name)
    {
        GC.KeepAlive(Library);
        return ObjCFrameworks.GetClass(name);
    }
}
