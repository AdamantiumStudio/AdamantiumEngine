using System;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Core.Extensions;

public static class TextureExtensions
{
    public static void TransitionImageLayout(this ITexture texture, TextureLayout newLayout)
    {
        var commandBuffer = texture.GraphicsDevice.BeginSingleTimeCommand();
        texture.RecordLayoutTransition(commandBuffer, newLayout);
        texture.GraphicsDevice.EndSingleTimeCommand(commandBuffer);
    }

    /// <summary>Records into <paramref name="commandBuffer"/> the barrier that takes the texture to
    /// <paramref name="layout"/>, so it runs with the rest of that buffer's work rather than in a submit of its own.</summary>
    public static void RecordLayoutTransition(this ITexture texture, CommandBuffer commandBuffer, TextureLayout layout)
    {
        var oldLayout = (ImageLayout)texture.Layout;
        var newLayout = (ImageLayout)layout;
        var imageMemoryBarrier = new ImageMemoryBarrier2
        {
            OldLayout = oldLayout,
            NewLayout = newLayout,
            SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED,
            DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED,
            Image = texture.GetImage(),
            SubresourceRange = new ImageSubresourceRange()
        };

        imageMemoryBarrier.SubresourceRange.BaseMipLevel = 0;
        imageMemoryBarrier.SubresourceRange.LevelCount = Constants.VK_REMAINING_MIP_LEVELS;
        imageMemoryBarrier.SubresourceRange.BaseArrayLayer = 0;
        // All layers: with a count of 1 only layer 0 of an array texture changed layout.
        imageMemoryBarrier.SubresourceRange.LayerCount = Constants.VK_REMAINING_ARRAY_LAYERS;

        // The aspect is the image's, whatever layout it goes to: a depth buffer that rests readable is still depth.
        if (newLayout == ImageLayout.DepthStencilAttachmentOptimal || texture.SurfaceFormat.HasDepthFormat())
        {
            imageMemoryBarrier.SubresourceRange.AspectMask = ImageAspectFlagBits.DepthBit;

            if (texture.SurfaceFormat.HasStencilFormat())
            {
                imageMemoryBarrier.SubresourceRange.AspectMask |= ImageAspectFlagBits.StencilBit;
            }
        }
        else
        {
            imageMemoryBarrier.SubresourceRange.AspectMask = ImageAspectFlagBits.ColorBit;
        }

        PipelineStageFlagBits2 sourceStage;
        PipelineStageFlagBits2 destinationStage;

        switch (oldLayout)
        {
            case ImageLayout.Undefined:
                // Image layout is undefined (or does not matter)
                // Only valid as initial layout
                // No flags required, listed only for completeness
                imageMemoryBarrier.SrcAccessMask = 0;
                sourceStage = PipelineStageFlagBits2.TopOfPipeBit;
                break;

            case ImageLayout.Preinitialized:
                // Image is preinitialized
                // Only valid as initial layout for linear images, preserves memory contents
                // Make sure host writes have been finished
                imageMemoryBarrier.SrcAccessMask = 0;
                sourceStage = PipelineStageFlagBits2.TopOfPipeBit;
                break;

            case ImageLayout.ColorAttachmentOptimal:
                // Image is a color attachment
                // Make sure any writes to the color buffer have been finished
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.ColorAttachmentWriteBit;
                sourceStage = PipelineStageFlagBits2.ColorAttachmentOutputBit;
                break;

            case ImageLayout.DepthStencilAttachmentOptimal:
                // Image is a depth/stencil attachment
                // Make sure any writes to the depth/stencil buffer have been finished
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.DepthStencilAttachmentWriteBit;
                sourceStage = PipelineStageFlagBits2.EarlyFragmentTestsBit;
                break;

            case ImageLayout.TransferSrcOptimal:
                // Image is a transfer source
                // Make sure any reads from the image have been finished
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.TransferReadBit;
                sourceStage = PipelineStageFlagBits2.AllTransferBit;
                break;

            case ImageLayout.TransferDstOptimal:
                // Image is a transfer destination
                // Make sure any writes to the image have been finished
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.TransferWriteBit;
                sourceStage = PipelineStageFlagBits2.AllTransferBit;
                break;

            case ImageLayout.ShaderReadOnlyOptimal:
                // Image is read by a shader
                // Make sure any shader reads from the image have been finished
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.ShaderReadBit;
                sourceStage = PipelineStageFlagBits2.FragmentShaderBit;
                break;
            case ImageLayout.PresentSrcKhr:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.None;
                sourceStage = PipelineStageFlagBits2.BottomOfPipeBit;
                break;
            case ImageLayout.General:
                // Host image copy read the image (Texture.Save); the access happened on the host.
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.HostReadBit;
                sourceStage = PipelineStageFlagBits2.HostBit;
                break;
            default:
                throw new ArgumentException(
                    $"Transferring from {texture.Layout} image layout is not supported yet");
        }

        switch (newLayout)
        {
            case ImageLayout.TransferDstOptimal:
                // Image will be used as a transfer destination
                // Make sure any writes to the image have been finished
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.TransferWriteBit;
                destinationStage = PipelineStageFlagBits2.AllTransferBit;
                break;

            case ImageLayout.TransferSrcOptimal:
                // Image will be used as a transfer source
                // Make sure any reads from the image have been finished
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.TransferReadBit;
                destinationStage = PipelineStageFlagBits2.AllTransferBit;
                break;

            case ImageLayout.ColorAttachmentOptimal:
                // Image will be used as a color attachment
                // Make sure any writes to the color buffer have been finished
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.ColorAttachmentWriteBit;
                destinationStage = PipelineStageFlagBits2.ColorAttachmentOutputBit;
                break;

            case ImageLayout.DepthStencilAttachmentOptimal:
                // Image layout will be used as a depth/stencil attachment
                // Make sure any writes to depth/stencil buffer have been finished
                imageMemoryBarrier.DstAccessMask |= AccessFlagBits2.DepthStencilAttachmentReadBit |
                                                    AccessFlagBits2.DepthStencilAttachmentWriteBit;
                destinationStage = PipelineStageFlagBits2.EarlyFragmentTestsBit;
                break;

            case ImageLayout.ShaderReadOnlyOptimal:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.ShaderReadBit;
                destinationStage = PipelineStageFlagBits2.FragmentShaderBit;
                break;
            case ImageLayout.PresentSrcKhr:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.None;
                destinationStage = PipelineStageFlagBits2.BottomOfPipeBit;
                break;
            case ImageLayout.General:
                // Will be read by host image copy (Texture.Save) right after this transition.
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.HostReadBit;
                destinationStage = PipelineStageFlagBits2.HostBit;
                break;
            default:
                throw new ArgumentException($"Transferring to {newLayout} is not handled yet");
        }

        imageMemoryBarrier.SrcStageMask = sourceStage;
        imageMemoryBarrier.DstStageMask = destinationStage;

        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            PImageMemoryBarriers = new[] { imageMemoryBarrier },
            ImageMemoryBarrierCount = 1
        });

        texture.Layout = layout;
    }
}