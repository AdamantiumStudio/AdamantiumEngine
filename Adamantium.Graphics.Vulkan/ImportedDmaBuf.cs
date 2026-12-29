namespace Adamantium.Graphics.Vulkan;

/// <summary>A DMA-BUF a shared surface holds imported for the frames its producer draws into it again.</summary>
internal readonly record struct ImportedDmaBuf(DmaBufKey Key, ImportedTexture Image);
