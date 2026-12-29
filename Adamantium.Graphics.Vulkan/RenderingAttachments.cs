using System;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The color and depth attachments a rendering draws into and their clear values, filled anew for each rendering so beginning one allocates nothing; for the thread that draws.</summary>
internal sealed class RenderingAttachments
{
    private readonly RenderingInfo info = new();
    private readonly Extent2D extent = new();
    private readonly float[] clearChannels = new float[4];
    private readonly ClearValue colorClear = new();
    private readonly ClearDepthStencilValue depthStencilClear = new();
    private readonly ClearValue depthClear = new();
    private readonly RenderingAttachmentInfo depth = new();
    private RenderingAttachmentInfo[] colors = [];

    public RenderingAttachments()
    {
        info.RenderArea = new Rect2D { Offset = new Offset2D(), Extent = extent };
        colorClear.Color = new ClearColorValue { Float32 = clearChannels };
        depthClear.DepthStencil = depthStencilClear;
        depth.ClearValue = depthClear;
    }

    /// <summary>Sets the values the attachments that clear are cleared to.</summary>
    public void SetClear(Color color, float depthValue, uint stencil)
    {
        var channels = color.ToVector4();
        clearChannels[0] = channels.X;
        clearChannels[1] = channels.Y;
        clearChannels[2] = channels.Z;
        clearChannels[3] = channels.W;
        depthStencilClear.Depth = depthValue;
        depthStencilClear.Stencil = stencil;
    }

    /// <summary>The color attachment at <paramref name="index"/>, emptied of what it was set to before.</summary>
    public RenderingAttachmentInfo Color(int index)
    {
        if (index >= colors.Length)
        {
            var grown = new RenderingAttachmentInfo[index + 1];
            colors.CopyTo(grown, 0);
            for (var i = colors.Length; i < grown.Length; i++)
            {
                grown[i] = new RenderingAttachmentInfo { ClearValue = colorClear };
            }

            colors = grown;
        }

        var attachment = colors[index];
        attachment.ResolveMode = ResolveModeFlagBits.None;
        attachment.ResolveImageView = null;
        attachment.ResolveImageLayout = ImageLayout.Undefined;
        return attachment;
    }

    /// <summary>The depth attachment, emptied of what it was set to before.</summary>
    public RenderingAttachmentInfo Depth()
    {
        depth.ResolveMode = ResolveModeFlagBits.None;
        depth.ResolveImageView = null;
        depth.ResolveImageLayout = ImageLayout.Undefined;
        return depth;
    }

    /// <summary>Begins rendering on <paramref name="commands"/> into the first <paramref name="colorCount"/> color attachments and, if asked, the depth one as depth and stencil, then lets go of their views.</summary>
    public void Begin(CommandBuffer commands, RenderingFlagBits flags, int colorCount, bool withDepth, bool withStencil,
        uint width, uint height, uint layers)
    {
        info.Flags = flags;
        extent.Width = width;
        extent.Height = height;
        info.LayerCount = layers;
        info.PColorAttachments = colors.AsMemory(0, colorCount);
        info.ColorAttachmentCount = (uint)colorCount;
        info.PDepthAttachment = withDepth ? depth : null;
        info.PStencilAttachment = withDepth && withStencil ? depth : null;
        commands.BeginRendering(info);

        for (var i = 0; i < colorCount; i++)
        {
            colors[i].ImageView = null;
            colors[i].ResolveImageView = null;
        }

        depth.ImageView = null;
        depth.ResolveImageView = null;
    }
}
