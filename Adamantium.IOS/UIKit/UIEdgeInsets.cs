using System.Runtime.InteropServices;

namespace Adamantium.IOS.UIKit;

/// <summary>How far in from the edges of a rectangle something is, in points.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct UIEdgeInsets(double Top, double Left, double Bottom, double Right);
