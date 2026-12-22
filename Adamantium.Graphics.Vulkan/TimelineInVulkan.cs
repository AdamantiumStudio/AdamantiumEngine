using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan objects of a timeline this backend made.</summary>
internal static class TimelineInVulkan
{
    extension(TimelineSemaphore timeline)
    {
        public VulkanTimelineImplementation Vulkan => (VulkanTimelineImplementation)timeline.Implementation;

        /// <summary>The timeline's Vulkan semaphore.</summary>
        public Semaphore GetSemaphore() => timeline.Vulkan.Semaphore;
    }
}
