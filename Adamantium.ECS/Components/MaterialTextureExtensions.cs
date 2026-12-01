namespace Adamantium.ECS.Components;

/// <summary>What a <see cref="MaterialTexture"/> slot holds.</summary>
public static class MaterialTextureExtensions
{
    /// <summary>Whether the slot holds colors in sRGB - albedo and emission - not data.</summary>
    public static bool HoldsColors(this MaterialTexture slot) =>
        slot is MaterialTexture.Albedo or MaterialTexture.Emissive;
}
