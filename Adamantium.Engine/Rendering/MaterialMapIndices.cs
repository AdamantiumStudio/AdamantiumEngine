using System.Runtime.InteropServices;

namespace Adamantium.Engine.Rendering;

/// <summary>Where a copy's maps beside its color are in the resource heap, by index: the shaders' <c>maps</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MaterialMapIndices(uint MetallicRoughness, uint Normal, uint Occlusion, uint Emissive)
{
    /// <summary>No maps at all.</summary>
    public static readonly MaterialMapIndices None =
        new(MeshInstance.NoMap, MeshInstance.NoMap, MeshInstance.NoMap, MeshInstance.NoMap);
}
