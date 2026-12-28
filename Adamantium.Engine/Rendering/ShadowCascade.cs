using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>One of the squares round the eye the shadows of a directional light are drawn into, as the engine's shaders
/// read it (<c>Includes/ClusteredLights.fxh</c>). Places are told in the view space of the camera drawn for.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ShadowCascade
{
    /// <summary>Where across the square a place lies, 0 to 1 from its one side to the other: the place along X, Y and
    /// Z, and W more.</summary>
    public Vector4F Across;

    /// <summary>Where down the square a place lies, as <see cref="Across"/>.</summary>
    public Vector4F Down;

    /// <summary>How near the light a place is, the greater the nearer, as <see cref="Across"/>.</summary>
    public Vector4F Near;

    /// <summary>The slot of its texture on the drawing device: how near the light what first meets it stands.</summary>
    public uint Map;

    /// <summary>How many texels a side it has.</summary>
    public uint Side;

    /// <summary>From which nearness, X, to which, Y, places take their shadow from it: farther along the light not all
    /// that casts one there is drawn.</summary>
    public Vector2F Between;
}
