using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>A light in a camera's view space, as the engine's shaders read it (<c>Includes/ClusteredLights.fxh</c>): what
/// <see cref="ClusterLightExtensions.ToClusterLight"/> makes of a scene's light, for an effect that lights its own
/// surfaces by the scene's lights.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ClusterLight
{
    /// <summary>A <see cref="Kind"/>: a light at a point, sending its light every way.</summary>
    public const uint Point = 0;

    /// <summary>A <see cref="Kind"/>: a light at a point, sending its light within a cone.</summary>
    public const uint Spot = 1;

    /// <summary>A <see cref="Kind"/>: a light from afar, the same way everywhere.</summary>
    public const uint Directional = 2;

    /// <summary>xyz: where the light is; w: how far it reaches.</summary>
    public Vector4F PositionRange;

    /// <summary>rgb: its color times its strength; w: the cosine of its cone's outer half-angle.</summary>
    public Vector4F ColorCosOuter;

    /// <summary>xyz: the way it shines; w: the cosine of its cone's inner half-angle.</summary>
    public Vector4F DirectionCosInner;

    /// <summary>An <see cref="IsShaded"/>: <see cref="Shade"/> stands in the light's way.</summary>
    public const uint InShade = 1;

    /// <summary>An <see cref="IsShaded"/>: what <see cref="Shadow"/> holds stands in the light's way.</summary>
    public const uint InShadow = 2;

    /// <summary>What kind of light it is: <see cref="Point"/>, <see cref="Spot"/> or <see cref="Directional"/>.</summary>
    public uint Kind;

    /// <summary>Which it is of the view's lights that cast shadows, from 1; 0 for one that casts none. The largest
    /// number for one whose shadows are seen in mirrors alone.</summary>
    public uint ShadowNumber;

    /// <summary>The radius of what gives the light, in meters; of a directional light the tangent of half the angle it
    /// is seen across. 0 for a sharp shadow.</summary>
    public float SourceSize;

    /// <summary>What stands in its way: <see cref="InShade"/> and <see cref="InShadow"/>, or 0 for nothing. A
    /// directional light's alone.</summary>
    public uint IsShaded;

    /// <summary>The address on the drawing device of the <see cref="LightShade"/> it comes through.</summary>
    public ulong Shade;

    /// <summary>The address on the drawing device of the <see cref="SunShadow"/> cast in it.</summary>
    public ulong Shadow;
}
