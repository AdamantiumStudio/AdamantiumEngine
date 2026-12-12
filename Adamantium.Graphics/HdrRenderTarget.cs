using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

/// <summary>A render target of a scene in high dynamic range - linear values without a ceiling, in half floats, with
/// samples or without - and the copies its glow is made in, each half the size of the one before.</summary>
public sealed class HdrRenderTarget : RenderTarget
{
    // The glow's copies stop when the smaller side reaches this, or at so many.
    private const uint SmallestGlow = 8;
    private const int MostGlowCopies = 7;

    private readonly IRenderTarget[] glowCopies;

    private HdrRenderTarget(IGraphicsDevice device, TextureDescription description, string name)
        : base(device, description, name)
    {
        // Copies the GPU has no memory for: the target let go with them, none of it kept.
        try
        {
            glowCopies = MakeGlowCopies(device, description.Width, description.Height, name);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The copies the glow is made in, from half the target's size down; none for a target too small.</summary>
    public IReadOnlyList<IRenderTarget> GlowCopies => glowCopies;

    /// <summary>A target of <paramref name="width"/> by <paramref name="height"/> with <paramref name="samples"/>, and
    /// its glow copies.</summary>
    public static HdrRenderTarget New(IGraphicsDevice device, uint width, uint height, MSAALevel samples, string name = "")
    {
        var description = new TextureDescription
        {
            Width = width,
            Height = height,
            Depth = 1,
            Dimension = TextureDimension.Texture2D,
            ArrayLayers = 1,
            Usage = ImageUsageFlagBits.ColorAttachmentBit | ImageUsageFlagBits.SampledBit,
            Format = Format.R16G16B16A16_SFLOAT,
            DesiredImageLayout = ImageLayout.ColorAttachmentOptimal,
            ImageTiling = ImageTiling.Optimal,
            ImageType = ImageType._2d,
            MipLevels = 1,
            SharingMode = SharingMode.Exclusive,
            ImageAspect = ImageAspectFlagBits.ColorBit,
            Samples = samples
        };
        return new HdrRenderTarget(device, description, name);
    }

    protected override void Dispose(bool disposeManaged)
    {
        // None yet when the target itself, or a copy, could not be made.
        if (disposeManaged && glowCopies != null)
        {
            foreach (var copy in glowCopies)
            {
                copy.Dispose();
            }
        }

        base.Dispose(disposeManaged);
    }

    // The glow's copies, each half the one before, from half the target's size.
    private static IRenderTarget[] MakeGlowCopies(IGraphicsDevice device, uint width, uint height, string name)
    {
        var copies = new List<IRenderTarget>();
        width /= 2;
        height /= 2;
        try
        {
            while (copies.Count < MostGlowCopies && Math.Min(width, height) >= SmallestGlow)
            {
                copies.Add(device.CreateRenderTarget(width, height, MSAALevel.None, Format.R16G16B16A16_SFLOAT,
                    ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, $"{name} glow {copies.Count + 1}"));
                width /= 2;
                height /= 2;
            }
        }
        catch
        {
            // Those made before the one the GPU had no memory for.
            foreach (var copy in copies)
            {
                copy.Dispose();
            }

            throw;
        }

        return copies.ToArray();
    }
}
