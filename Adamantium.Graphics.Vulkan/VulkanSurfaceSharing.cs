using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>How a Vulkan device shares surfaces: external memory and timeline semaphores, or within itself.</summary>
internal sealed class VulkanSurfaceSharing : ISurfaceSharing
{
    private readonly VulkanGraphicsDevice _device;

    public VulkanSurfaceSharing(VulkanGraphicsDevice device)
    {
        _device = device;
    }

    public bool CanExport(SharedHandleType? handleType = null) =>
        VulkanSharedSurfaceImplementation.HasSemaphoreFeature(_device,
            handleType ?? VulkanSharedSurfaceImplementation.DefaultHandleType,
            ExternalSemaphoreFeatureFlagBits.ExportableBit);

    public bool CanImport(SharedHandleType? handleType = null) =>
        handleType == SharedHandleType.HostMemory || VulkanSharedSurfaceImplementation.HasSemaphoreFeature(_device,
            handleType ?? VulkanSharedSurfaceImplementation.DefaultHandleType,
            ExternalSemaphoreFeatureFlagBits.ImportableBit);

    public bool CanCopyFrom(SharedHandleType handleType, SurfaceFormat format) =>
        VulkanSharedSurfaceImplementation.CanCopyFrom(_device, handleType, format);

    public bool CanCopyFrom(SurfaceFormat format, ulong modifier, int planeCount, uint width, uint height) =>
        CanCopyFrom(SharedHandleType.DmaBuf, format)
        && _device.Adapter.ImportsDmaBuf(format.VulkanFormat(),
            (ImageUsageFlagBits)VulkanSharedSurfaceImplementation.ImportedTextureUsage, modifier, planeCount, width,
            height);

    public ISharedSurfaceImplementation CreateInDevice() =>
        new VulkanSharedSurfaceImplementation(_device, SharedSurfaceKind.InDevice,
            VulkanSharedSurfaceImplementation.DefaultHandleType);

    public ISharedSurfaceImplementation CreateExportable(SharedHandleType? handleType)
    {
        var resolved = handleType ?? VulkanSharedSurfaceImplementation.DefaultHandleType;
        if (!CanExport(resolved))
        {
            throw new NotSupportedException($"{_device.Adapter.AdapterProperties.DeviceName} cannot export timeline " +
                                            "semaphores as " +
                                            $"{VulkanSharedSurfaceImplementation.ToSemaphoreHandleType(resolved)} " +
                                            "handles, so it cannot share a surface through them.");
        }

        return new VulkanSharedSurfaceImplementation(_device, SharedSurfaceKind.Exported, resolved);
    }

    public ISharedSurfaceImplementation Import(SharedSurfaceDescriptor descriptor)
    {
        if (descriptor.HandleType == SharedHandleType.HostMemory)
        {
            return new VulkanSharedSurfaceImplementation(_device, SharedSurfaceKind.InHostMemory,
                descriptor.HandleType, descriptor);
        }

        if (!CanImport(descriptor.HandleType))
        {
            var semaphores = VulkanSharedSurfaceImplementation.ToSemaphoreHandleType(descriptor.HandleType);
            throw new NotSupportedException($"{_device.Adapter.AdapterProperties.DeviceName} cannot import timeline " +
                                            $"semaphores from {semaphores} handles, so it cannot import a surface " +
                                            "shared through them.");
        }

        return new VulkanSharedSurfaceImplementation(_device, SharedSurfaceKind.Imported, descriptor.HandleType,
            descriptor);
    }

    public ISharedSurfaceProducer CreateHostMemoryProducer(ISharedSurfaceConsumer consumer, SurfaceFormat format,
        uint largestWidth = 0, uint largestHeight = 0, uint slotCount = 3) =>
        new HostMemorySurfaceProducer(_device, consumer, format, largestWidth, largestHeight, slotCount);
}
