namespace Adamantium.Graphics.Vulkan;

/// <summary>A DMA-BUF imported as a texture, told from another: one buffer (by its inode) of one modifier and size is laid
/// out one way, which its first plane and the count of planes say.</summary>
internal readonly record struct DmaBufKey(ulong Buffer, ulong Modifier, uint Width, uint Height, int Planes,
    ulong Offset, uint Stride);
