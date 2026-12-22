namespace Adamantium.Graphics.Core;

/// <summary>The color a sampler clamped to the border reads outside a texture; values match VkBorderColor.</summary>
public enum SamplerBorderColor
{
    FloatTransparentBlack = 0,
    IntTransparentBlack = 1,
    FloatOpaqueBlack = 2,
    IntOpaqueBlack = 3,
    FloatOpaqueWhite = 4,
    IntOpaqueWhite = 5
}
