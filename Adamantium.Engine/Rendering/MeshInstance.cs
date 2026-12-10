using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>One drawn copy of a mesh as a lit pass reads it from the instance buffer: where it stands, its color, and
/// the palette of its joints when it is skinned. Laid out as the shaders' <c>MeshInstance</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct MeshInstance
{
    /// <summary>Where the copy stands, as the camera sees the world.</summary>
    public readonly Matrix4x4F World;

    /// <summary>Its color where it has no texture, and its alpha, which a texture's alpha multiplies.</summary>
    public readonly Vector4F Albedo;

    /// <summary>The first matrix of its joints' palette in the palette buffer.</summary>
    public readonly uint PaletteFirst;

    /// <summary>How many joints its palette holds; 0 for a mesh drawn unbent.</summary>
    public readonly uint PaletteCount;

    /// <summary>Its texture's index in the resource heap seen as an array of textures; a textured pass only.</summary>
    public readonly uint Texture;

    /// <summary>Below this alpha an opaque pass leaves a pixel out; 0 keeps every pixel.</summary>
    public readonly float AlphaCutoff;

    /// <summary>The light it gives off, its strength in; the alpha is 1 when its normal map holds the mesh's own normals
    /// (<see cref="Adamantium.ECS.Components.Material.IsNormalMapInObjectSpace"/>), 0 when it bends the tangent frame.
    /// </summary>
    public readonly Vector4F Emission;

    /// <summary>Its metalness, roughness, how much its normal map bends and how much its occlusion map darkens.</summary>
    public readonly Vector4F Surface;

    /// <summary>Its maps' indices, <see cref="NoMap"/> where it has none.</summary>
    public readonly MaterialMapIndices Maps;

    /// <summary>x: how far from the eye its vertices start morphing into its coarser level, y: how far they have all the
    /// way (<see cref="Adamantium.ECS.Components.MeshData.Morphs"/>); none when y is not past x. z: the edges meeting a
    /// coarser neighbour (<see cref="Adamantium.ECS.Components.MeshData.CoarserEdges"/>), whose vertices morph all the
    /// way, as its low four bits; those meeting finer neighbours (<see cref="Adamantium.ECS.Components.MeshData.FinerEdges"/>),
    /// whose vertices stay, as the next four. w: unused.</summary>
    public readonly Vector4F Morph;

    /// <summary>Its surface layers' tiles (<see cref="Adamantium.ECS.Components.SurfaceLayers"/>), <see cref="NoMap"/>
    /// past the last.</summary>
    public readonly Vector4<uint> LayerTiles;

    /// <summary>Where the mesh's origin falls on the hexes its layers are laid by.</summary>
    public readonly LayerOrigin LayerOrigin;

    /// <summary>How far its layers' tiles run before they repeat, at their finest scale.</summary>
    public readonly float LayerTileSize;

    /// <summary>The map of its layers' shares, <see cref="NoMap"/> when it lays none.</summary>
    public readonly uint LayerWeights;

    /// <summary>1 when its texture and maps are read with their edge texels going on
    /// (<see cref="Adamantium.ECS.Components.TextureEdge.Clamp"/>), 0 when they repeat.</summary>
    public readonly uint ClampsTextures;

    /// <summary>Its ground's coloring in the frame's colorings (<see cref="Adamantium.ECS.Components.GroundColoring"/>),
    /// <see cref="NoMap"/> when it has none.</summary>
    public readonly uint GroundColoring;

    /// <summary>xyz: where the centre of its ground's ball is in the mesh's own space; w: 1 for a round ground, 0 for a
    /// flat one, whose up is -Y.</summary>
    public readonly Vector4F GroundCenter;

    /// <summary>xyz: where the mesh's origin falls in the span its ground's finer relief repeats over, from its ball's
    /// centre - from its parent's origin for a flat ground - worked out in double; w: the span, in metres. None without
    /// finer relief.</summary>
    public readonly Vector4F GroundDetailPlace;

    /// <summary>An index that names no texture.</summary>
    public const uint NoMap = uint.MaxValue;

    /// <summary>No surface layers' tiles at all.</summary>
    public static readonly Vector4<uint> NoLayerTiles = new(NoMap, NoMap, NoMap, NoMap);

    public MeshInstance(Matrix4x4F world, Vector4F albedo, uint paletteFirst, uint paletteCount, uint texture,
        float alphaCutoff, Vector4F emission, Vector4F surface, MaterialMapIndices maps, Vector4F morph,
        Vector4<uint> layerTiles, LayerOrigin layerOrigin, float layerTileSize, uint layerWeights, bool clampsTextures,
        uint groundColoring, Vector4F groundCenter, Vector4F groundDetailPlace)
    {
        GroundColoring = groundColoring;
        GroundCenter = groundCenter;
        GroundDetailPlace = groundDetailPlace;
        LayerTiles = layerTiles;
        LayerOrigin = layerOrigin;
        LayerTileSize = layerTileSize;
        LayerWeights = layerWeights;
        ClampsTextures = clampsTextures ? 1u : 0u;
        Morph = morph;
        World = world;
        Albedo = albedo;
        PaletteFirst = paletteFirst;
        PaletteCount = paletteCount;
        Texture = texture;
        AlphaCutoff = alphaCutoff;
        Emission = emission;
        Surface = surface;
        Maps = maps;
    }
}
