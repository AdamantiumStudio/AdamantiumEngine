using System;
using Adamantium.MacOS.Foundation;

namespace Adamantium.MacOS.CoreGraphics;

/// <summary>Color spaces, for a layer to say what its pixels mean: the desktop shows them unchanged without one, too
/// bright on a display of more colors.</summary>
public static class CGColorSpace
{
    /// <summary>A color space of sRGB, owned by the caller (<see cref="CoreGraphicsInterop.Release"/>).</summary>
    public static IntPtr CreateStandardRgb() => CreateNamed("kCGColorSpaceSRGB");

    /// <summary>A color space of sRGB's colors in linear light, brighter than white too, owned by the caller
    /// (<see cref="CoreGraphicsInterop.Release"/>).</summary>
    public static IntPtr CreateExtendedLinearRgb() => CreateNamed("kCGColorSpaceExtendedLinearSRGB");

    private static IntPtr CreateNamed(string text)
    {
        var name = NSString.Create(text);
        var space = CoreGraphicsInterop.CreateNamedColorSpace(name);
        NSObject.Release(name);
        return space;
    }
}
