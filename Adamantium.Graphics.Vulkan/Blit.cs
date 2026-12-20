using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>A scaled copy of an area of one image's level onto an area of another's, filled anew for each recording so it allocates nothing; for one thread at a time.</summary>
internal sealed class Blit
{
    private readonly ImageBlit blit = new();
    private readonly ImageSubresourceLayers source = new() { AspectMask = ImageAspectFlagBits.ColorBit };
    private readonly ImageSubresourceLayers target = new() { AspectMask = ImageAspectFlagBits.ColorBit };
    private readonly Offset3D[] sourceCorners = [new(), new()];
    private readonly Offset3D[] targetCorners = [new(), new()];

    public Blit()
    {
        blit.SrcSubresource = source;
        blit.DstSubresource = target;
        blit.SrcOffsets = sourceCorners;
        blit.DstOffsets = targetCorners;
    }

    /// <summary>Records into <paramref name="commands"/> a blit of <paramref name="from"/>, <paramref name="fromDepth"/> deep, of a level of <paramref name="sourceImage"/> over <paramref name="into"/>, <paramref name="intoDepth"/> deep, of a level of <paramref name="targetImage"/>, every one of <paramref name="layers"/>.</summary>
    public void Record(CommandBuffer commands, Image sourceImage, uint sourceLevel, Rectangle<int> from, int fromDepth,
        Image targetImage, uint targetLevel, Rectangle<int> into, int intoDepth, uint layers, Filter filter)
    {
        source.MipLevel = sourceLevel;
        source.LayerCount = layers;
        target.MipLevel = targetLevel;
        target.LayerCount = layers;
        SetCorners(sourceCorners, from, fromDepth);
        SetCorners(targetCorners, into, intoDepth);
        commands.BlitImage(sourceImage, ImageLayout.TransferSrcOptimal, targetImage, ImageLayout.TransferDstOptimal, 1, blit,
            filter);
    }

    private static void SetCorners(Offset3D[] corners, Rectangle<int> area, int depth)
    {
        corners[0].X = area.X;
        corners[0].Y = area.Y;
        corners[0].Z = 0;
        corners[1].X = area.X + area.Width;
        corners[1].Y = area.Y + area.Height;
        corners[1].Z = depth;
    }
}
