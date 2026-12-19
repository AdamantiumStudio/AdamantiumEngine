namespace Adamantium.Graphics.Core;

/// <summary>What a texture's memory is arranged for; values match VkImageLayout.</summary>
public enum TextureLayout
{
    Undefined = 0,
    General = 1,
    ColorTarget = 2,
    DepthStencilTarget = 3,
    DepthStencilReadOnly = 4,
    ShaderRead = 5,
    CopySource = 6,
    CopyDestination = 7,
    Preinitialized = 8,
    Present = 1000001002
}
