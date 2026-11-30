namespace Adamantium.ECS.Components;

public static class MaterialTextureExtensions
{
    /// <summary>Whether the slot holds colors in sRGB - albedo and emission - not data.</summary>
    public static bool HoldsColors(this MaterialTexture slot) =>
        slot is MaterialTexture.Albedo or MaterialTexture.Emissive;
}
