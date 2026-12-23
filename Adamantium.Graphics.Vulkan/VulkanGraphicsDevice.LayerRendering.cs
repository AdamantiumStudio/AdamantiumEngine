using System;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

// Copying into one layer of a texture, or into a texture from a buffer.
internal partial class VulkanGraphicsDevice
{
    public void CopyIntoTexture(IBuffer source, ITexture target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if ((source.Usage & BufferUsageFlags.TransferSrc) == 0)
            throw new ArgumentException("The buffer is not made to be copied from (TransferSrc)", nameof(source));

        var depth = Math.Max(1u, target.Depth);
        var needed = (ulong)target.SurfaceFormat.SizeInBytesOf(target.Width, target.Height) * depth;
        if (source.TotalSize < needed)
            throw new ArgumentException($"The buffer holds {source.TotalSize} bytes; the texture's level takes {needed}",
                nameof(source));

        RefuseWhileIssuingAside(nameof(CopyIntoTexture));
        var commands = CurrentCommandBuffer;
        var levels = Math.Max(1u, target.Info.SubresourceRange.LevelCount);
        // Whatever wrote the buffer - a shader, a copy, the host - done before it is read.
        commands.PipelineBarrier2(new DependencyInfo
        {
            BufferMemoryBarrierCount = 1,
            PBufferMemoryBarriers = new[]
            {
                new BufferMemoryBarrier2
                {
                    SrcStageMask = (ulong)PipelineStageFlagBits2.AllCommandsBit,
                    SrcAccessMask = (ulong)AccessFlagBits2.MemoryWriteBit,
                    DstStageMask = (ulong)PipelineStageFlagBits2.AllTransferBit,
                    DstAccessMask = (ulong)AccessFlagBits2.TransferReadBit,
                    SrcQueueFamilyIndex = ~0U,
                    DstQueueFamilyIndex = ~0U,
                    Buffer = source.GetBuffer(),
                    Offset = 0,
                    Size = ~0UL
                }
            }
        });
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.TransferWriteBit,
            ImageLayout.Undefined, ImageLayout.TransferDstOptimal, ShaderReaders,
            PipelineStageFlagBits2.AllTransferBit, 0, levels, 0, 1);
        var copy = new BufferImageCopy
        {
            ImageSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.ColorBit, LayerCount = 1 },
            ImageOffset = new Offset3D(),
            ImageExtent = new Extent3D { Width = target.Width, Height = target.Height, Depth = depth }
        };
        commands.CopyBufferToImage(source.GetBuffer(), target.GetImage(), ImageLayout.TransferDstOptimal, 1, copy);
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.TransferWriteBit, AccessFlagBits2.ShaderReadBit,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlagBits2.AllTransferBit,
            ShaderReaders, 0, levels, 0, 1);
        if (levels > 1)
            VulkanTextureImplementation.FillMipmaps(this, commands, target, levels, 1, _blit);

        target.Layout = TextureLayout.ShaderRead;
    }

    public void CopyIntoBuffer(ITexture source, IBuffer target, uint width, uint height)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (source.MSAALevel != MSAALevel.None)
            throw new ArgumentException("A texture of many samples is resolved before it is copied.", nameof(source));

        if ((target.Usage & BufferUsageFlags.TransferDst) == 0)
            throw new ArgumentException("The buffer is not made to be copied into (TransferDst)", nameof(target));

        var needed = (ulong)source.SurfaceFormat.SizeInBytesOf(width, height);
        if (target.TotalSize < needed)
            throw new ArgumentException($"The buffer holds {target.TotalSize} bytes; the picture takes {needed}",
                nameof(target));

        RefuseWhileIssuingAside(nameof(CopyIntoBuffer));
        var commands = CurrentCommandBuffer;
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.ColorAttachmentWriteBit, AccessFlagBits2.TransferReadBit,
            ImageLayout.ColorAttachmentOptimal, ImageLayout.TransferSrcOptimal,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.AllTransferBit, 0, ~0U);
        var copy = new BufferImageCopy
        {
            BufferRowLength = width,
            BufferImageHeight = height,
            ImageSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.ColorBit, LayerCount = 1 },
            ImageOffset = new Offset3D(),
            ImageExtent = new Extent3D
                { Width = Math.Min(source.Width, width), Height = Math.Min(source.Height, height), Depth = 1 }
        };
        commands.CopyImageToBuffer(source.GetImage(), ImageLayout.TransferSrcOptimal, target.GetBuffer(), 1, copy);
        commands.PipelineBarrier2(new DependencyInfo
        {
            MemoryBarrierCount = 1,
            PMemoryBarriers = new[]
            {
                new MemoryBarrier2
                {
                    SrcStageMask = PipelineStageFlagBits2.AllTransferBit,
                    SrcAccessMask = AccessFlagBits2.TransferWriteBit,
                    DstStageMask = PipelineStageFlagBits2.HostBit,
                    DstAccessMask = AccessFlagBits2.HostReadBit
                }
            }
        });
        // Drawn on again as it was - loaded, blended over - so read as well as written.
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.TransferReadBit,
            AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.TransferSrcOptimal, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
    }

    public void CopyIntoLayer(ITexture source, ITexture target, uint layer)
    {
        RefuseWhileIssuingAside(nameof(CopyIntoLayer));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, Math.Max(1u, target.Info.SubresourceRange.LayerCount));
        var commands = CurrentCommandBuffer;
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.ColorAttachmentWriteBit, AccessFlagBits2.TransferReadBit,
            ImageLayout.ColorAttachmentOptimal, ImageLayout.TransferSrcOptimal,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.AllTransferBit, 0, ~0U);
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.TransferWriteBit,
            ImageLayout.Undefined, ImageLayout.TransferDstOptimal,
            ShaderReaders, PipelineStageFlagBits2.AllTransferBit, 0, 1, layer, 1);
        var copy = new ImageCopy
        {
            SrcSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.ColorBit, LayerCount = 1 },
            DstSubresource = new ImageSubresourceLayers
                { AspectMask = ImageAspectFlagBits.ColorBit, BaseArrayLayer = layer, LayerCount = 1 },
            SrcOffset = new Offset3D(),
            DstOffset = new Offset3D(),
            Extent = new Extent3D
                { Width = Math.Min(source.Width, target.Width), Height = Math.Min(source.Height, target.Height), Depth = 1 }
        };
        commands.CopyImage(source.GetImage(), ImageLayout.TransferSrcOptimal, target.GetImage(),
            ImageLayout.TransferDstOptimal, 1, copy);
        // Drawn on again as it was - loaded, blended over - so read as well as written.
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.TransferReadBit,
            AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.TransferSrcOptimal, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.TransferWriteBit, AccessFlagBits2.ShaderReadBit,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, ShaderReaders, 0, 1, layer, 1);
    }
}
