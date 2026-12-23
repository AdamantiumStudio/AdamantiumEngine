using System;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;
using VulkanBuffer = Adamantium.Vulkan.Core.Buffer;

namespace Adamantium.Graphics.Vulkan;

/// <summary>Memory of the process imported into a device (VK_EXT_external_memory_host), with a buffer bound to it.</summary>
internal sealed class ImportedHostMemory : IMemoryAllocation
{
    // Vulkan frees memory only through the device that allocated it.
    private readonly VulkanGraphicsDevice _device;

    private ImportedHostMemory(VulkanGraphicsDevice device, DeviceMemory memory, nuint address, ulong size)
    {
        _device = device;
        Memory = memory;
        MappedBase = address;
        Size = size;
    }

    public DeviceMemory Memory { get; }

    public ulong Offset => 0;

    public ulong Size { get; }

    public nuint MappedBase { get; }

    /// <summary>Whether <paramref name="device"/> imports the memory of the process as its own.</summary>
    public static bool CanImport(VulkanGraphicsDevice device) =>
        device.Adapter.HostPointerAlignment != 0
        && device.MainDevice.IsExtensionEnabled(Constants.VK_EXT_EXTERNAL_MEMORY_HOST_EXTENSION_NAME);

    /// <summary>A buffer such memory is bound to, with none yet.</summary>
    public static VulkanBuffer CreateBuffer(VulkanGraphicsDevice device, ulong size, BufferUsageFlagBits usage) =>
        device.LogicalDevice.CreateBuffer(new BufferCreateInfo
        {
            Size = size,
            Usage = usage,
            SharingMode = SharingMode.Exclusive,
            PNext = new ExternalMemoryBufferCreateInfo { HandleTypes = ExternalMemoryHandleTypeFlagBits.HostAllocationBitExt }
        });

    /// <summary>Imports <paramref name="size"/> bytes at <paramref name="address"/> and binds <paramref name="buffer"/> to
    /// them; throws <see cref="NotSupportedException"/> when the device takes none of it.</summary>
    public static ImportedHostMemory Bind(VulkanGraphicsDevice device, VulkanBuffer buffer, nuint address, ulong size)
    {
        var result = device.MainDevice.AllocateMemory(new MemoryAllocateInfo
        {
            AllocationSize = size,
            MemoryTypeIndex = FindMemoryType(device, buffer, address),
            PNext = new ImportMemoryHostPointerInfoEXT
            {
                HandleType = ExternalMemoryHandleTypeFlagBits.HostAllocationBitExt,
                PHostPointer = address
            }
        }, out var memory);
        if (result != Result.Success)
        {
            throw new NotSupportedException($"The process's memory could not be imported: {result}.");
        }

        result = device.LogicalDevice.BindBufferMemory(buffer, memory, 0);
        if (result != Result.Success)
        {
            device.Destroy(memory);
            throw new NotSupportedException($"The imported memory could not be bound: {result}.");
        }

        return new ImportedHostMemory(device, memory, address, size);
    }

    public void Dispose() => _device.Destroy(Memory);

    private static uint FindMemoryType(VulkanGraphicsDevice device, VulkanBuffer buffer, nuint address)
    {
        var result = device.LogicalDevice.GetMemoryHostPointerPropertiesEXT(
            ExternalMemoryHandleTypeFlagBits.HostAllocationBitExt, address, out var hostProperties);
        if (result != Result.Success)
        {
            throw new NotSupportedException($"The device takes no memory of the process: {result}.");
        }

        var requirements = device.LogicalDevice.GetBufferMemoryRequirements(buffer);
        var typeBits = requirements.MemoryTypeBits & hostProperties.MemoryTypeBits;
        const MemoryPropertyFlags coherent = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent;
        if (!device.Adapter.TryFindMemoryIndex(typeBits, coherent, out var typeIndex)
            && !device.Adapter.TryFindMemoryIndex(typeBits, MemoryPropertyFlags.HostVisible, out typeIndex)
            && !device.Adapter.TryFindMemoryIndex(typeBits, 0, out typeIndex))
        {
            throw new NotSupportedException($"No memory type takes the process's memory (0x{typeBits:X}).");
        }

        return typeIndex;
    }
}
