using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What a <see cref="SurfaceFormat"/> is in Vulkan's terms, and back: the same number.</summary>
internal static class SurfaceFormatInVulkan
{
    /// <summary>The Vulkan format of <paramref name="format"/>.</summary>
    public static Format VulkanFormat(this SurfaceFormat format) => (Format)format.Value;

    /// <summary>The format of Vulkan's <paramref name="format"/>.</summary>
    public static SurfaceFormat ToSurfaceFormat(this Format format) => (PixelFormat)format;
}
