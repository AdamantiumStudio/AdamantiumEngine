using System;

namespace Adamantium.Graphics.Core;

/// <summary>What a texture is made for; values match VkImageUsageFlagBits.</summary>
[Flags]
public enum TextureUsage : uint
{
    None = 0,
    CopySource = 1,
    CopyDestination = 2,
    Sampled = 4,
    Storage = 8,
    ColorTarget = 16,
    DepthStencilTarget = 32,
    Transient = 64,
    InputAttachment = 128,
    HostTransfer = 4194304
}
