using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>Files moved and copied as the system does it.</summary>
public static unsafe class NSFileManager
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSFileManager");
    private static readonly IntPtr DefaultManagerSelector = ObjCRuntime.RegisterSelector("defaultManager");
    private static readonly IntPtr TrashSelector = ObjCRuntime.RegisterSelector("trashItemAtURL:resultingItemURL:error:");
    private static readonly IntPtr CopySelector = ObjCRuntime.RegisterSelector("copyItemAtURL:toURL:error:");

    /// <summary>Moves the file or folder at <paramref name="path"/> to the Trash; false when it stays where it is.</summary>
    public static bool MoveToTrash(string path)
    {
        var url = NSURL.Create(path);
        return ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, IntPtr*, byte>)ObjCRuntime.MessageSend)(
            NSObject.Send(Class, DefaultManagerSelector), TrashSelector, url, null, null) != 0;
    }

    /// <summary>Copies the file or folder at <paramref name="path"/>, with all in it, to <paramref name="copy"/>, where
    /// there is none yet; false when it cannot.</summary>
    public static bool Copy(string path, string copy) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, byte>)ObjCRuntime.MessageSend)(
            NSObject.Send(Class, DefaultManagerSelector), CopySelector, NSURL.Create(path), NSURL.Create(copy),
            null) != 0;
}
