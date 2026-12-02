namespace Adamantium.Graphics.Core.Assets;

/// <summary>What a texture's values are: linear data, or colors in sRGB the GPU decodes as it samples them.</summary>
public enum TextureColorSpace
{
    /// <summary>Read as they are: normals, roughness, occlusion, or colors stored linear.</summary>
    Linear,

    /// <summary>Colors in sRGB, read through an sRGB format: decoded before filtering and mip-mapping.</summary>
    Srgb
}
