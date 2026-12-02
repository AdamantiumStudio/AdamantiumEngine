namespace Adamantium.Graphics.Core.Assets;

/// <summary>A way of loading a picture as a texture that keeps it apart from the others: its color space and whether its
/// mip levels are made.</summary>
internal readonly record struct TextureVariant(TextureColorSpace ColorSpace, bool GenerateMipmaps);
