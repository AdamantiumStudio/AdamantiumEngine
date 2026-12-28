using System.Runtime.InteropServices;

namespace Adamantium.Engine.Rendering;

/// <summary>The shadows cast in a directional light, as the engine's shaders read them
/// (<c>Includes/ClusteredLights.fxh</c>).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SunShadow
{
    /// <summary>The address on the drawing device of its <see cref="ShadowCascade"/>s, the narrowest first.</summary>
    public ulong Cascades;

    /// <summary>How many there are.</summary>
    public uint Count;

    /// <summary>How much of the light a shadow holds back, nought to one.</summary>
    public float Share;
}
