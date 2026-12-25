using System;
using System.Runtime.InteropServices;

namespace Adamantium.Graphics.Metal;

/// <summary>The functions of Apple's IOSurface framework that tell what a surface holds.</summary>
internal static partial class IOSurfaceInterop
{
    /// <summary>'BGRA': 8 bits a channel.</summary>
    public const uint Bgra = 0x42475241;

    /// <summary>'420v': NV12 of television's range.</summary>
    public const uint Nv12Limited = 0x34323076;

    /// <summary>'420f': NV12 of all the values.</summary>
    public const uint Nv12Full = 0x34323066;

    private const string Library = "/System/Library/Frameworks/IOSurface.framework/IOSurface";

    [LibraryImport(Library, EntryPoint = "IOSurfaceGetPixelFormat")]
    public static partial uint GetPixelFormat(IntPtr surface);

    [LibraryImport(Library, EntryPoint = "IOSurfaceGetWidth")]
    public static partial nuint GetWidth(IntPtr surface);

    [LibraryImport(Library, EntryPoint = "IOSurfaceGetHeight")]
    public static partial nuint GetHeight(IntPtr surface);
}
