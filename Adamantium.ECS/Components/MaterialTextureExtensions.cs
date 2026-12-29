using Adamantium.Graphics.Core.Assets;

namespace Adamantium.ECS.Components;

/// <summary>What a <see cref="MaterialTexture"/> slot holds and how its texture is loaded.</summary>
public static class MaterialTextureExtensions
{
    /// <summary>Whether the slot holds colors in sRGB - albedo and emission - not data.</summary>
    public static bool HoldsColors(this MaterialTexture slot) =>
        slot is MaterialTexture.Albedo or MaterialTexture.Emissive;

    /// <summary>How the slot's texture is loaded: cached once, from its path as it is, as colors or as data.</summary>
    public static TextureLoadOptions LoadOptions(this MaterialTexture slot) => new()
    {
        AllowDuplication = false, IgnoreRootDirectory = true,
        ColorSpace = slot.HoldsColors() ? TextureColorSpace.Srgb : TextureColorSpace.Linear
    };
}
