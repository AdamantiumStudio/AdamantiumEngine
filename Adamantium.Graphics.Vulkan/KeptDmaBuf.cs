namespace Adamantium.Graphics.Vulkan;

/// <summary>A DMA-BUF a <see cref="SharedSurface"/> keeps imported for the frames its producer draws into it again.
/// </summary>
internal readonly record struct KeptDmaBuf(DmaBufKey Key, SharedSurface Image);
