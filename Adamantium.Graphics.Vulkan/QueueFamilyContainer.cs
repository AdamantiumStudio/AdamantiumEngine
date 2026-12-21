using System.Collections.Generic;
using System.Linq;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The families of queues of a physical device.</summary>
internal sealed class QueueFamilyContainer
{
    private readonly List<QueueFamilyInfo> _familyInfos;

    public PhysicalDevice PhysicalDevice { get; }

    public QueueFamilyContainer(PhysicalDevice physicalDevice)
    {
        PhysicalDevice = physicalDevice;
        _familyInfos = new List<QueueFamilyInfo>();
    }

    public IReadOnlyList<QueueFamilyInfo> FamilyInfos => _familyInfos;

    public void AddQueueFamily(QueueFamilyInfo info)
    {
        _familyInfos.Add(info);
    }

    public bool CanPresent(QueueFamilyInfo info, SurfaceKHR surface)
    {
        if (surface == null) return true;

        PhysicalDevice.GetPhysicalDeviceSurfaceSupport(info.FamilyIndex, surface, out var presentSupport);
        return presentSupport;
    }

    public uint GetPresentFamilyIndex(SurfaceKHR surface)
    {
        foreach (var familyInfo in _familyInfos)
        {
            PhysicalDevice.GetPhysicalDeviceSurfaceSupport(familyInfo.FamilyIndex, surface, out var presentSupport);
            if (presentSupport) break;
            return familyInfo.FamilyIndex;
        }

        return 0;
    }

    public QueueFamilyInfo GetFamilyInfo(QueueFlagBits flags)
    {
        return _familyInfos.FirstOrDefault(x => x.Type.HasFlag(flags));
    }

    public bool IsGraphicsQueueEqualsTransferQueue()
    {
        var graphicsQueue = _familyInfos.FirstOrDefault(x => x.Type.HasFlag(QueueFlagBits.GraphicsBit));
        var transferQueue = _familyInfos.FirstOrDefault(x => x.Type.HasFlag(QueueFlagBits.TransferBit) && !x.Type.HasFlag(QueueFlagBits.GraphicsBit));

        return graphicsQueue == transferQueue;
    }
}
