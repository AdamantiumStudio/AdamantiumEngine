using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>A ball of air that dims and colours the sunlight going through it - a planet's - as the scene's shaders read
/// it: each point lit by a directional light gets as much of it as comes through this air to that very point, so the
/// ground reddens along the line of sunset, seen from a hill or from orbit.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SunlightAir
{
    /// <summary>How wide and high <see cref="Transmittance"/> is, in texels.</summary>
    public const int TableWidth = 256;
    public const int TableHeight = 64;

    /// <summary>The air's centre in the camera's view space.</summary>
    public Vector3F Centre;

    /// <summary>How many of the world's metres one of the lengths below spans.</summary>
    public float UnitLength;

    /// <summary>The radius of the ground under the air, and of the air's top.</summary>
    public float Bottom;
    public float Top;

    /// <summary>The address on the drawing device of the table of how much light gets through - <see cref="TableWidth"/>
    /// by <see cref="TableHeight"/> texels of four halves, row after row: the height down as the distance to the horizon,
    /// the angle across as the distance to the air's top between its least and its most there (Bruneton 2017).</summary>
    public ulong Transmittance;
}
