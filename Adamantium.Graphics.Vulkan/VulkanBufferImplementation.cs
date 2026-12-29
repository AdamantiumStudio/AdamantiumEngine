using System;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;
using VkBuffer = Adamantium.Vulkan.Core.Buffer;

namespace Adamantium.Graphics.Vulkan;

/// <summary>A buffer in Vulkan: its handle, the memory allocated for it and the copies into it.</summary>
internal sealed unsafe class VulkanBufferImplementation : IBufferImplementation
{
    private readonly VulkanGraphicsDevice _device;
    private readonly IBuffer _buffer;
    private IMemoryAllocation _allocation;
    private bool _hostVisible;
    private ulong _deviceAddress;

    public VulkanBufferImplementation(VulkanGraphicsDevice device, IBuffer buffer)
    {
        _device = device;
        _buffer = buffer;
    }

    public VkBuffer Handle { get; private set; }

    /// <summary>What was allocated for the buffer: nothing for one over the process's memory.</summary>
    public ulong DeviceMemoryBytes { get; private set; }

    public nuint MappedPointer => _allocation.MappedBase;

    private VulkanGraphicsDevice Device => _device;

    public void Create(ulong size, BufferUsageFlags usage, MemoryPropertyFlags memory)
    {
        CheckNotMade();
        CreateBuffer(size, usage, memory, out var handle, out _allocation);
        Handle = handle;
        DeviceMemoryBytes = _allocation.Size;
        _hostVisible = memory.HasFlag(MemoryPropertyFlags.HostVisible);
        _deviceAddress = 0;
    }

    public void ImportHostMemory(nuint address, ulong size, BufferUsageFlags usage)
    {
        CheckNotMade();
        if (!ImportedHostMemory.CanImport(Device))
        {
            throw new NotSupportedException($"{Device.Adapter.Name} takes no memory of the process.");
        }

        Handle = ImportedHostMemory.CreateBuffer(Device, size, (BufferUsageFlagBits)usage);
        _allocation = ImportedHostMemory.Bind(Device, Handle, address, size);
        _hostVisible = true;
    }

    public void Write(DataPointer data, ulong offset)
    {
        if (_hostVisible)
        {
            Copy(_allocation, data, offset);
            return;
        }

        CreateBuffer(data.Size, BufferUsageFlags.TransferSrc,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent,
            out var stagingBuffer, out var stagingAllocation);
        try
        {
            Copy(stagingAllocation, data, 0);
            var commandBuffer = Device.BeginSingleTimeCommand();
            commandBuffer.CopyBuffer(stagingBuffer, Handle, 1, new BufferCopy { Size = data.Size, DstOffset = offset });
            Device.EndSingleTimeCommand(commandBuffer);
        }
        finally
        {
            Device.Destroy(stagingBuffer);
            stagingAllocation.Dispose();
        }
    }

    public void CopyFromAside(IBuffer source, ulong size)
    {
        var submitted = Device.SubmitAside(commands => RecordCopy(commands, source.GetBuffer(), size), [], []);
        if (submitted != Result.Success)
            throw new GraphicsEngineException($"The copy into a buffer could not be submitted: {submitted}");
    }

    public Task<byte[]> ReadAsync(ulong size)
    {
        if (!_hostVisible)
        {
            throw new InvalidOperationException("Only a host-visible buffer is read; this one is device-local.");
        }

        Device.DeviceWaitIdle();
        return Task.FromResult(new Span<byte>((void*)_allocation.MappedBase, checked((int)size)).ToArray());
    }

    public ulong GetDeviceAddress()
    {
        if (_deviceAddress != 0) return _deviceAddress;

        return _deviceAddress = Device.LogicalDevice.GetBufferDeviceAddress(new BufferDeviceAddressInfo { Buffer = Handle });
    }

    public void Dispose()
    {
        Device.Destroy(Handle);
        _allocation?.Dispose();
        _allocation = null;
        DeviceMemoryBytes = 0;
    }

    private static void Copy(IMemoryAllocation allocation, DataPointer data, ulong offset)
    {
        System.Buffer.MemoryCopy(data.Pointer.ToPointer(), (void*)(allocation.MappedBase + (nuint)offset), data.Size,
            data.Size);
    }

    private void CheckNotMade()
    {
        if (Handle != null)
        {
            throw new InvalidOperationException("The buffer is made already.");
        }
    }

    private void RecordCopy(CommandBuffer commands, VkBuffer source, ulong size)
    {
        commands.CopyBuffer(source, Handle, 1, new BufferCopy { Size = size });
        commands.PipelineBarrier2(new DependencyInfo
        {
            MemoryBarrierCount = 1,
            PMemoryBarriers = new[]
            {
                new MemoryBarrier2
                {
                    SrcStageMask = PipelineStageFlagBits2.AllTransferBit,
                    SrcAccessMask = AccessFlagBits2.TransferWriteBit,
                    DstStageMask = PipelineStageFlagBits2.AllCommandsBit,
                    DstAccessMask = AccessFlagBits2.MemoryReadBit | AccessFlagBits2.MemoryWriteBit
                }
            }
        });
    }

    private void CreateBuffer(ulong size, BufferUsageFlags usage, MemoryPropertyFlags memoryProperties,
        out VkBuffer buffer, out IMemoryAllocation allocation)
    {
        if ((usage & (BufferUsageFlags.StorageBuffer | BufferUsageFlags.UniformBuffer)) != 0)
        {
            usage |= BufferUsageFlags.ShaderDeviceAddress;
        }

        var bufferInfo = new BufferCreateInfo
        {
            Size = size,
            Usage = (BufferUsageFlagBits)usage,
            SharingMode = SharingMode.Exclusive
        };

        var created = Device.LogicalDevice.CreateBuffer(bufferInfo);
        IMemoryAllocation allocated = null;
        try
        {
            var memoryRequirements = Device.LogicalDevice.GetBufferMemoryRequirements(created);
            // Cached is only faster to read, and not every card has such memory.
            if (!Device.Adapter.TryFindMemoryIndex(memoryRequirements.MemoryTypeBits, memoryProperties,
                    out var memoryTypeIndex) && memoryProperties.HasFlag(MemoryPropertyFlags.HostVisible)
                && !Device.Adapter.TryFindMemoryIndex(memoryRequirements.MemoryTypeBits,
                    memoryProperties & ~MemoryPropertyFlags.HostCached, out memoryTypeIndex))
            {
                throw new NotSupportedException(
                    $"None of the memory types the buffer may take (0x{memoryRequirements.MemoryTypeBits:X}) is {memoryProperties}.");
            }

            allocated = Device.MainDevice.MemoryAllocator.Allocate(
                memoryRequirements.Size,
                memoryRequirements.Alignment,
                memoryTypeIndex,
                memoryRequirements.MemoryTypeBits,
                usage.HasFlag(BufferUsageFlags.ShaderDeviceAddress));

            var result = Device.LogicalDevice.BindBufferMemory(created, allocated.Memory, allocated.Offset);
            if (result != Result.Success)
            {
                throw new GraphicsEngineException("Failed to bind buffer memory to buffer");
            }
        }
        catch
        {
            Device.Destroy(created);
            allocated?.Dispose();
            throw;
        }

        buffer = created;
        allocation = allocated;
    }
}
