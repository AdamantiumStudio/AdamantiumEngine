using System;
using System.Collections.Generic;
using Adamantium.Graphics;

namespace Adamantium.ECS.Components;

/// <summary>One of a <see cref="Material"/>'s pictures: its texture, where it came from, and whether it holds colors -
/// read through an sRGB format - or data. <see cref="All"/> lists every one, for what goes over them alike.</summary>
public sealed class MaterialMap
{
    private readonly Func<Material, Texture> texture;
    private readonly Action<Material, Texture> setTexture;
    private readonly Func<Material, string> path;

    private MaterialMap(bool holdsColors, Func<Material, Texture> texture, Action<Material, Texture> setTexture,
        Func<Material, string> path)
    {
        HoldsColors = holdsColors;
        this.texture = texture;
        this.setTexture = setTexture;
        this.path = path;
    }

    /// <summary>The surface's color, the light it gives off - colors; its metalness and roughness, normals and occlusion -
    /// data.</summary>
    public static IReadOnlyList<MaterialMap> All { get; } =
    [
        new(true, material => material.Texture, (material, map) => material.Texture = map,
            material => material.TexturePath),
        new(false, material => material.MetallicRoughnessTexture, (material, map) => material.MetallicRoughnessTexture = map,
            material => material.MetallicRoughnessPath),
        new(false, material => material.NormalTexture, (material, map) => material.NormalTexture = map,
            material => material.NormalMapPath),
        new(false, material => material.OcclusionTexture, (material, map) => material.OcclusionTexture = map,
            material => material.OcclusionMapPath),
        new(true, material => material.EmissiveTexture, (material, map) => material.EmissiveTexture = map,
            material => material.EmissiveMapPath)
    ];

    /// <summary>Whether the picture holds colors in sRGB, not data.</summary>
    public bool HoldsColors { get; }

    public Texture TextureOf(Material material) => texture(material);

    public void SetTexture(Material material, Texture map) => setTexture(material, map);

    /// <summary>Where the picture came from; null when it has none.</summary>
    public string PathOf(Material material) => path(material);
}
