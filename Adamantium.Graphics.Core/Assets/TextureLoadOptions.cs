namespace Adamantium.Graphics.Core.Assets;

/// <summary>How a picture is loaded as a texture.</summary>
public class TextureLoadOptions : AssetLoadOptions
{
    /// <summary>A picture of colors, cached once: an 8-bit one decoded from sRGB, a floating one linear already.</summary>
    public static TextureLoadOptions Colors => new() { AllowDuplication = false, ColorSpace = TextureColorSpace.Srgb };

    /// <summary>What the picture's values are; linear by default.</summary>
    public TextureColorSpace ColorSpace { get; set; }

    /// <summary>Whether the smaller mip levels are made on the GPU; a picture with levels of its own keeps them.</summary>
    public bool GenerateMipmaps { get; set; } = true;

    // Each way of loading the same picture is a texture of its own; the default way is a plain load's.
    public override object Variant => ColorSpace == TextureColorSpace.Linear && GenerateMipmaps
        ? null
        : new TextureVariant(ColorSpace, GenerateMipmaps);
}
