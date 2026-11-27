using System;
using System.Collections.Generic;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using GraphicsDevice = Adamantium.Graphics.GraphicsDevice;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's frame in linear light without a ceiling, beside the output's frame, its size and samples, tested
/// against the same depth: opened before the sky, closed after the scene, its brightest light spread into a glow and the
/// whole brought to the output's frame by the AgX tone curve, each sample before they are averaged.</summary>
internal sealed class HighDynamicRangeFrame
{
    // The glow's copies stop when the smaller side reaches this, or at so many.
    private const uint SmallestGlow = 8;
    private const int MostGlowCopies = 7;

    private const ColorComponentFlagBits AllChannels = ColorComponentFlagBits.RBit | ColorComponentFlagBits.GBit
                                                       | ColorComponentFlagBits.BBit | ColorComponentFlagBits.ABit;

    private readonly IGraphicsDevice device;
    private readonly ToneMapEffect effect;
    private readonly IRenderTarget[] targets = new IRenderTarget[1];
    private readonly IRenderTarget[] pictureTargets = new IRenderTarget[1];
    private IRenderTarget sceneLight;
    private IRenderTarget[] glowCopies = [];
    private IRenderTarget frame;
    private ColorComponentFlagBits frameChannels;
    private Color frameClearColor;

    public HighDynamicRangeFrame(IGraphicsDevice device)
    {
        this.device = device;
        effect = new ToneMapEffect(device);
    }

    /// <summary>Whether what is drawn goes into the linear frame now.</summary>
    public bool IsOpen => frame != null;

    /// <summary>Leaves the output's frame for the linear one, cleared to nothing: its alpha is how much the scene covers,
    /// which the tone curve lays it over the output's frame by.</summary>
    public void Open()
    {
        var current = device.CurrentRenderTarget;
        EnsureTargets(current, device.MSAALevel);
        frameChannels = device.ColorComponentFlags;
        frameClearColor = device.ClearColor;
        device.SuspendRendering();
        try
        {
            FrameDrawing.KeepDepthForNextPass(device);
            FrameDrawing.PrepareToDraw(device, sceneLight);
            targets[0] = sceneLight;
            device.SetRenderTargets(targets);
            device.ClearColor = Colors.Transparent;
            device.ColorComponentFlags = AllChannels;
            device.BeginRendering(device.CurrentCommandBuffer, keepDepth: true);
        }
        catch
        {
            ReturnTo(current);
            throw;
        }

        frame = current;
    }

    /// <summary>Closes the linear frame, makes its glow, and lays it over the output's frame through the tone curve, the
    /// light taken <paramref name="exposure"/> stops brighter and <paramref name="glow"/> of it spread into the glow.
    /// Nothing while it is not open.</summary>
    public void Close(float exposure, float glow, Viewport viewport, Rect2D scissor)
    {
        if (frame is not { } returnTo)
        {
            return;
        }

        frame = null;
        device.SuspendRendering();
        FrameDrawing.PrepareToRead(device, sceneLight);
        var samples = !ReferenceEquals(sceneLight.ResolveTexture, sceneLight);
        if (samples)
        {
            // The tone curve reads each sample of it; the glow, the resolved copy.
            device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, sceneLight, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit);
        }

        FrameDrawing.KeepDepthForNextPass(device);
        var glowing = glow > 0 && glowCopies.Length > 0;
        try
        {
            if (glowing)
            {
                DrawGlow(viewport, scissor);
            }
        }
        finally
        {
            ReturnTo(returnTo);
        }

        var descriptors = ((GraphicsDevice)device).DescriptorManager;
        effect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        // Without a glow, the frame itself stands in for it, its share none.
        effect.Glow.SetValue(descriptors.TextureIndex(glowing ? glowCopies[0].ResolveTexture : sceneLight.ResolveTexture));
        effect.ToneMapping.SetValue(new Vector4F(MathF.Pow(2f, exposure), glowing ? Math.Clamp(glow, 0f, 1f) : 0f,
            Math.Max(1, glowCopies.Length), 0f));
        effect.FrameStep.SetValue(new Vector2F(1f / sceneLight.Width, 1f / sceneLight.Height));
        if (samples)
        {
            effect.SceneSamples.SetResource(sceneLight);
            effect.SceneLightSamples.SetValue((uint)sceneLight.MSAALevel);
            FrameDrawing.DrawOverTarget(device, effect.ToneMapToneMapSamplesPass, ColorBlendEquations.Premultiplied);
        }
        else
        {
            effect.SceneLight.SetValue(descriptors.TextureIndex(sceneLight.ResolveTexture));
            FrameDrawing.DrawOverTarget(device, effect.ToneMapToneMapPass, ColorBlendEquations.Premultiplied);
        }
    }

    /// <summary>Lets go of the frames, once the frames in flight are done with them, and of the effect.</summary>
    public void Release()
    {
        ReleaseTargets();
        effect.Dispose();
    }

    private void ReturnTo(IRenderTarget output)
    {
        device.ColorComponentFlags = frameChannels;
        device.ClearColor = frameClearColor;
        targets[0] = output;
        device.SetRenderTargets(targets);
        device.ResumeRendering();
    }

    // The linear frame copied smaller and smaller, then each copy blurred and added to the one twice its size.
    private void DrawGlow(Viewport viewport, Rect2D scissor)
    {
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
            ITexture source = sceneLight.ResolveTexture;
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

    // One step of the glow: the source read into the target, which it replaces or is added to.
    private void DrawGlowStep(IEffectPass pass, ITexture source, IRenderTarget target, ColorBlendEquationEXT blend,
        bool adding)
    {
        effect.GlowSource.SetValue(((GraphicsDevice)device).DescriptorManager.TextureIndex(source));
        effect.GlowStep.SetValue(new Vector4F(1f / target.Width, 1f / target.Height, 1f / source.Width,
            1f / source.Height));
        FrameDrawing.DrawPicture(device, pass, target, blend, adding, pictureTargets);
    }

    // The linear frame the size and samples of the output's, and the glow's copies, each half the one before, from half
    // its size: made anew when the output's frame changes, the old ones let go once the frames in flight are done.
    private void EnsureTargets(IRenderTarget output, MSAALevel samples)
    {
        if (sceneLight is { IsDisposed: false } && sceneLight.Width == output.Width
            && sceneLight.Height == output.Height && sceneLight.MSAALevel == samples)
        {
            return;
        }

        ReleaseTargets();
        sceneLight = device.CreateRenderTarget(output.Width, output.Height, samples,
            Format.R16G16B16A16_SFLOAT, ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, "Scene light");
        var copies = new List<IRenderTarget>();
        var width = output.Width / 2;
        var height = output.Height / 2;
        while (copies.Count < MostGlowCopies && Math.Min(width, height) >= SmallestGlow)
        {
            copies.Add(device.CreateRenderTarget(width, height, MSAALevel.None, Format.R16G16B16A16_SFLOAT,
                ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, $"Glow {copies.Count + 1}"));
            width /= 2;
            height /= 2;
        }

        glowCopies = copies.ToArray();
    }

    private void ReleaseTargets()
    {
        foreach (var target in (IRenderTarget[])[sceneLight, .. glowCopies])
        {
            if (target is IDisposable disposable && !target.IsDisposed)
                target.GraphicsDevice.AddToDeferDisposeQueue(disposable);
        }

        sceneLight = null;
        glowCopies = [];
    }
}
