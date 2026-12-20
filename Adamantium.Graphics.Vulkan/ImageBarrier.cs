using System.Threading;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>A barrier on levels and layers of one image, filled anew for each recording so it allocates nothing; any thread may record it.</summary>
internal sealed class ImageBarrier
{
    private readonly Lock gate = new();
    private readonly ImageSubresourceRange range = new();
    private readonly ImageMemoryBarrier2 barrier = new();
    private readonly DependencyInfo dependency = new();

    public ImageBarrier()
    {
        barrier.SrcQueueFamilyIndex = ~0U;
        barrier.DstQueueFamilyIndex = ~0U;
        barrier.SubresourceRange = range;
        dependency.PImageMemoryBarriers = new[] { barrier };
        dependency.ImageMemoryBarrierCount = 1;
    }

    /// <summary>Records into <paramref name="commands"/> the barrier of <paramref name="image"/>'s levels and layers given.</summary>
    public void Record(CommandBuffer commands, Image image, ImageAspectFlagBits aspect, AccessFlagBits2 sourceAccess,
        AccessFlagBits2 destinationAccess, ImageLayout oldLayout, ImageLayout newLayout, PipelineStageFlagBits2 sourceStages,
        PipelineStageFlagBits2 destinationStages, uint baseMipLevel, uint levelCount, uint baseArrayLayer, uint layerCount)
    {
        lock (gate)
        {
            range.AspectMask = aspect;
            range.BaseMipLevel = baseMipLevel;
            range.LevelCount = levelCount;
            range.BaseArrayLayer = baseArrayLayer;
            range.LayerCount = layerCount;
            barrier.SrcStageMask = sourceStages;
            barrier.DstStageMask = destinationStages;
            barrier.SrcAccessMask = sourceAccess;
            barrier.DstAccessMask = destinationAccess;
            barrier.OldLayout = oldLayout;
            barrier.NewLayout = newLayout;
            barrier.Image = image;
            commands.PipelineBarrier2(dependency);
            barrier.Image = null;
        }
    }
}
