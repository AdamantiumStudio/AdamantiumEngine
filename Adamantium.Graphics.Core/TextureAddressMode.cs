namespace Adamantium.Graphics.Core;

/// <summary>What a sampler reads outside a texture's edges; values match VkSamplerAddressMode.</summary>
public enum TextureAddressMode
{
    Repeat = 0,
    MirroredRepeat = 1,
    ClampToEdge = 2,
    ClampToBorder = 3,
    MirrorClampToEdge = 4
}
