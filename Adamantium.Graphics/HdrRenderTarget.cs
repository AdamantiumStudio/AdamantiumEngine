using System;
using System.Collections.Generic;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

/// <summary>A target that holds light without a ceiling - a scene drawn in high dynamic range - in half floats, with
/// samples or without. Once drawn, its brightest light is spread into a glow and the whole brought onto another target
/// by the AgX tone curve, each sample before they are averaged.</summary>
public sealed class HdrRenderTarget : RenderTarget
{
    // The glow's copies stop when the smaller side reaches this, or at so many.
    private const uint SmallestGlow = 8;
    private const int MostGlowCopies = 7;

    private readonly ToneMapEffect effect;
    private readonly IRenderTarget[] glowCopies;
    private float glowShare;

    private HdrRenderTarget(IGraphicsDevice device, TextureDescription description, string name)
        : base(device, description, name)
    {
        effect = new ToneMapEffect(device);
        glowCopies = MakeGlowCopies(device, description.Width, description.Height, name);
    }

    /// <summary>A target of <paramref name="width"/> by <paramref name="height"/> with <paramref name="samples"/>, and
    /// what it makes its glow in.</summary>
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

    /// <summary>Ends drawing into it - the drawing suspended already - readies it to be read, and spreads
    /// <paramref name="glow"/> of its light into the glow, 0 for none; the viewport and the scissor as given after.
    /// </summary>
    public void FinishDrawing(float glow, Viewport viewport, Rect2D scissor)
    {
        var device = GraphicsDevice;
        device.TransitionToShaderRead(this);
        if (!ReferenceEquals(ResolveTexture, this))
        {
            // The tone curve reads each sample of it; the glow, the resolved copy.
            device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, this, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit);
        }

        device.PreserveDepthBetweenPasses();
        glowShare = glow > 0 && glowCopies.Length > 0 ? Math.Clamp(glow, 0f, 1f) : 0f;
        if (glowShare > 0)
        {
            DrawGlow(viewport, scissor);
        }
    }

    /// <summary>Lays it over the device's current target through the tone curve, its light taken
    /// <paramref name="exposure"/> stops brighter, with the glow <see cref="FinishDrawing"/> made: where it covers
    /// nothing, what is behind shows.</summary>
    public void DrawOnto(float exposure)
    {
        var device = GraphicsDevice;
        var descriptors = device.MainDevice.DescriptorManager;
        effect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        // Without a glow, the light itself stands in for it, its share none.
        effect.Glow.SetValue(descriptors.TextureIndex(glowShare > 0 ? glowCopies[0].ResolveTexture : ResolveTexture));
        effect.ToneMapping.SetValue(new Vector4F(MathF.Pow(2f, exposure), glowShare, Math.Max(1, glowCopies.Length), 0f));
        effect.FrameStep.SetValue(new Vector2F(1f / Width, 1f / Height));
        if (!ReferenceEquals(ResolveTexture, this))
        {
            effect.SceneSamples.SetResource(this);
            effect.SceneLightSamples.SetValue((uint)MSAALevel);
            device.DrawScreenTriangle(effect.ToneMapFrameSamplesPass, ColorBlendEquations.Premultiplied);
        }
        else
        {
            effect.SceneLight.SetValue(descriptors.TextureIndex(ResolveTexture));
            device.DrawScreenTriangle(effect.ToneMapFramePass, ColorBlendEquations.Premultiplied);
        }
    }

    protected override void Dispose(bool disposeManaged)
    {
        if (disposeManaged)
        {
            foreach (var copy in glowCopies)
            {
                copy.Dispose();
            }

            effect.Dispose();
        }

        base.Dispose(disposeManaged);
    }

    // The light copied smaller and smaller, then each copy blurred and added to the one twice its size.
    private void DrawGlow(Viewport viewport, Rect2D scissor)
    {
        var device = GraphicsDevice;
        var depth = device.CurrentDepthStencilBuffer;
        var samples = device.MSAALevel;
        var clearColor = device.ClearColor;
        // The copies have neither depth nor samples.
        device.SetDepthBuffer(null);
        device.MSAALevel = MSAALevel.None;
        device.ClearColor = Colors.Transparent;
        effect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        try
        {
            ITexture source = ResolveTexture;
            foreach (var copy in glowCopies)
            {
                DrawGlowStep(effect.ToneMapGlowDownPass, source, copy, ColorBlendEquations.Opaque, adding: false);
                source = copy;
            }

            for (var i = glowCopies.Length - 2; i >= 0; i--)
            {
                DrawGlowStep(effect.ToneMapGlowUpPass, glowCopies[i + 1], glowCopies[i], ColorBlendEquations.Sum,
                    adding: true);
            }
        }
        finally
        {
            device.SetDepthBuffer(depth);
            device.MSAALevel = samples;
            device.ClearColor = clearColor;
            device.SetViewports(viewport);
            device.SetScissors(scissor);
        }
    }

    // One step of the glow: the source read into the copy, which it replaces or is added to.
    private void DrawGlowStep(IEffectPass pass, ITexture source, IRenderTarget copy, ColorBlendEquationEXT blend,
        bool adding)
    {
        effect.GlowSource.SetValue(GraphicsDevice.MainDevice.DescriptorManager.TextureIndex(source));
        effect.GlowStep.SetValue(new Vector4F(1f / copy.Width, 1f / copy.Height, 1f / source.Width, 1f / source.Height));
        GraphicsDevice.DrawScreenPass(pass, copy, blend, adding);
    }

    // The glow's copies, each half the one before, from half the target's size.
    private static IRenderTarget[] MakeGlowCopies(IGraphicsDevice device, uint width, uint height, string name)
    {
        var copies = new List<IRenderTarget>();
        width /= 2;
        height /= 2;
        while (copies.Count < MostGlowCopies && Math.Min(width, height) >= SmallestGlow)
        {
            copies.Add(device.CreateRenderTarget(width, height, MSAALevel.None, Format.R16G16B16A16_SFLOAT,
                ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, $"{name} glow {copies.Count + 1}"));
            width /= 2;
            height /= 2;
        }

        return copies.ToArray();
    }
}
