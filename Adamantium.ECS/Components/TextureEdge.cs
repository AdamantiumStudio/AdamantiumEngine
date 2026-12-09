namespace Adamantium.ECS.Components;

/// <summary>How a material's textures and maps are read past their edges - where a coarser level of them, or a slanted
/// look, reaches over.</summary>
public enum TextureEdge
{
    /// <summary>They repeat: past one edge lies the other, as on a tiled surface.</summary>
    Repeat,

    /// <summary>Their edge texels go on: a surface whose maps end where it ends - a piece of a generated ground, met by
    /// its neighbour there - takes nothing from the far side.</summary>
    Clamp
}
