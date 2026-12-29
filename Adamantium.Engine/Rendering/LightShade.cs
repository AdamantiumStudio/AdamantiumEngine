using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>What hangs high over a scene in the way of a directional light - clouds -, as the engine's shaders read it
/// (<c>Includes/ClusteredLights.fxh</c>): a square across the light of how much of it gets through, each texel one
/// straight way of it. Places are told in the view space of the camera drawn for.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct LightShade
{
    /// <summary>The address on the drawing device of how much of the light gets through, nought to one: a float a
    /// texel, row after row.</summary>
    public ulong Texels;

    /// <summary>How many texels a side the square has.</summary>
    public uint Side;

    /// <summary>How much of the light gets through where the square does not reach.</summary>
    public float Past;

    /// <summary>Where across the square a place lies, 0 to 1 from its one side to the other: the place along X, Y and
    /// Z, and W more.</summary>
    public Vector4F Across;

    /// <summary>Where down the square a place lies, as <see cref="Across"/>.</summary>
    public Vector4F Down;

    /// <summary>How high a place is, in the lengths of <see cref="Bottom"/> and <see cref="Top"/>, as
    /// <see cref="Across"/>.</summary>
    public Vector4F Height;

    /// <summary>How high what shades begins: all under it is shaded wholly, what is among it the less the
    /// higher.</summary>
    public float Bottom;

    /// <summary>How high what shades ends: nothing over it is shaded.</summary>
    public float Top;

    /// <summary>The share of the light that is lost besides, wherever a place under the top is: in a fog all of them
    /// lie in.</summary>
    public float Dimmed;

    /// <summary>Unused: as the shaders lay it out.</summary>
    public uint Reserved;
}
