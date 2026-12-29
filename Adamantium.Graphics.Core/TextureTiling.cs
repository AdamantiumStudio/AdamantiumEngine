namespace Adamantium.Graphics.Core;

/// <summary>How a texture's texels are laid out in memory; values match VkImageTiling.</summary>
public enum TextureTiling
{
    Optimal = 0,
    Linear = 1,
    DrmFormatModifier = 1000158000
}
