using Adamantium.Graphics.Core;
using VkBuffer = Adamantium.Vulkan.Core.Buffer;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan objects of a buffer this backend made.</summary>
internal static class BufferInVulkan
{
    extension(IBuffer buffer)
    {
        /// <summary>The buffer's Vulkan handle.</summary>
        public VkBuffer GetBuffer() => ((VulkanBufferImplementation)buffer.Implementation)?.Handle;
    }
}
