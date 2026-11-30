namespace Adamantium.ECS.Components;

/// <summary>A slot of a <see cref="Material"/> a texture goes in.</summary>
public enum MaterialTexture
{
    /// <summary>The surface's color.</summary>
    Albedo,

    /// <summary>Metalness in blue, roughness in green.</summary>
    MetallicRoughness,

    /// <summary>The normal map.</summary>
    Normal,

    /// <summary>The ambient occlusion map.</summary>
    Occlusion,

    /// <summary>The light the surface gives off.</summary>
    Emissive
}
