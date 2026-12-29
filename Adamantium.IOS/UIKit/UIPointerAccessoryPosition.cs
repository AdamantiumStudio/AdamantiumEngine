using System.Runtime.InteropServices;

namespace Adamantium.IOS.UIKit;

/// <summary>Where beside the pointer's shape something is: how many points off it, and at which angle, in radians
/// clockwise from above.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct UIPointerAccessoryPosition(double Offset, double Angle);
