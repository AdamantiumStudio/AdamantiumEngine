namespace Adamantium.ECS.Components;

/// <summary>How a material's surface is lit.</summary>
public enum LightingModel
{
    /// <summary>The Blinn-Phong model: diffuse light and a highlight from the surface's color alone, cheap.</summary>
    BlinnPhong,

    /// <summary>Physically based: metalness and roughness by Cook-Torrance, with the normal, occlusion and
    /// metal-and-roughness maps.</summary>
    PBR
}
