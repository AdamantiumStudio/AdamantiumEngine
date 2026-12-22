using System;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The device-memory sub-allocator: one per logical device, owned by <see cref="VulkanMainGraphicsDevice"/> and
/// shared by its render devices so they do not each claim a block of the scarce BAR heap.</summary>
internal interface IDeviceMemoryAllocator : IDisposable
{
    /// <summary>Reserves <paramref name="size"/> bytes of the given memory type; dispose the result to give them back.</summary>
    IMemoryAllocation Allocate(ulong size, ulong alignment, uint memoryTypeIndex, uint memoryTypeBits, bool deviceAddress);

    ulong BytesInBlocks { get; }
}
