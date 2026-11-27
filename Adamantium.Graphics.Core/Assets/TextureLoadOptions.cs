namespace Adamantium.Graphics.Core.Assets;

/// <summary>How a picture is taken as a texture: a color, which the GPU decodes from sRGB as it reads and filters it, or
/// data - normals, roughness, occlusion - read as it is.</summary>
public class TextureLoadOptions : AssetLoadOptions
{
    /// <summary>Whether the picture holds colors in sRGB.</summary>
    public bool Srgb { get; set; }

    public override string Variant => Srgb ? "sRGB" : null;
}
