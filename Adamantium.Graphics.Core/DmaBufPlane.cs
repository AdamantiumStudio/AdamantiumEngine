namespace Adamantium.Graphics.Core;

/// <summary>One plane of a texture shared as a DMA-BUF: the buffer's file descriptor, where the plane starts in it and
/// how many bytes one of its rows takes - as another API hands its texture over on Linux.</summary>
public readonly record struct DmaBufPlane(int Fd, ulong Offset, uint Stride);
