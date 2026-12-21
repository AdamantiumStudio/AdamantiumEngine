using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan timeline semaphore of a <see cref="TimelineSemaphore"/>.</summary>
internal sealed class VulkanTimelineImplementation : ITimelineImplementation
{
    private readonly VulkanGraphicsDevice _device;

    public VulkanTimelineImplementation(VulkanGraphicsDevice device)
    {
        _device = device;
        Semaphore = device.CreateTimelineSemaphore();
    }

    public Semaphore Semaphore { get; private set; }

    public ulong Value => _device.TimelineValueOf(Semaphore);

    public void Dispose()
    {
        if (Semaphore == null)
        {
            return;
        }

        _device.Destroy(Semaphore);
        Semaphore = null;
    }
}
