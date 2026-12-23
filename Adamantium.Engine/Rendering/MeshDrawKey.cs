using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Engine.Rendering;

/// <summary>What copies of a mesh must share to be drawn by one instanced call: the geometry, the pass, the render
/// state, whether its meshlets are drawn and whether each in a color of its own. Their textures may differ - each copy
/// names its own.</summary>
public readonly record struct MeshDrawKey(
    RenderGeometry Geometry,
    IEffectPass Pass,
    CullMode CullMode,
    bool DepthTest,
    bool DepthWrite,
    bool WireFrame,
    PrimitiveType? Topology,
    bool ByMeshlets = false,
    bool ColorsMeshlets = false)
{
    /// <summary>The render state the copies are drawn with.</summary>
    public RenderState State => new(WireFrame, CullMode, DepthTest, DepthWrite, Topology);
}
