using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>A ball of air that dims and colours the sunlight going through it - a planet's - as the scene's shaders read
/// it: each point lit by a directional light gets as much of it as comes through this air to that very point, so the
/// ground reddens along the line of sunset, seen from a hill or from orbit.</summary>
[StructLayout(LayoutKind.Sequential, Size = 112)]
public struct SunlightAir
{
    /// <summary>How wide <see cref="Transmittance"/> is, in texels.</summary>
    public const int TableWidth = 256;

    /// <summary>How high <see cref="Transmittance"/> is, in texels.</summary>
    public const int TableHeight = 64;

    /// <summary>The air's centre in the camera's view space.</summary>
    public Vector3F Centre;

    /// <summary>How many of the world's metres one of the lengths below spans.</summary>
    public float UnitLength;

    /// <summary>The radius of the ground under the air.</summary>
    public float Bottom;

    /// <summary>The radius of the air's top.</summary>
    public float Top;

    /// <summary>The address on the drawing device of the table of how much light gets through - <see cref="TableWidth"/>
    /// by <see cref="TableHeight"/> texels of four halves, row after row: the height down as the distance to the horizon,
    /// the angle across as the distance to the air's top between its least and its most there (Bruneton 2017). The first
    /// three halves are the light's share, the fourth how long a way through haze as thick as at the ground the light
    /// goes.</summary>
    public ulong Transmittance;

    /// <summary>How much more light the haze takes over one of the lengths, at the ground where the camera is, than
    /// <see cref="Transmittance"/> says - less, where negative; nought for air alike everywhere.</summary>
    public Vector3F Haze;

    /// <summary>The address on the drawing device of the shade: how much of the light gets through what hangs in the air
    /// - clouds - nought to one, a float a texel, <see cref="ShadeSide"/> texels a side, row after row; each texel is one
    /// straight way towards the light. Nothing shades where it does not reach.</summary>
    public ulong Shade;

    /// <summary>How many texels a side <see cref="Shade"/> has; nought for no shade.</summary>
    public uint ShadeSide;

    /// <summary>How high over the ground what hangs in the air begins: it shades all under that wholly, and what is among
    /// it the less the higher.</summary>
    public float ShadeBottom;

    /// <summary>Where across <see cref="Shade"/> a place in the camera's view space lies, 0 to 1 from its one side to the
    /// other: the place along X, Y and Z, and W more.</summary>
    public Vector4F ShadeAcross;

    /// <summary>Where down <see cref="Shade"/> it lies, as <see cref="ShadeAcross"/>.</summary>
    public Vector4F ShadeDown;

    /// <summary>How high over the ground what hangs in the air ends: nothing over that is shaded.</summary>
    public float ShadeTop;
}
