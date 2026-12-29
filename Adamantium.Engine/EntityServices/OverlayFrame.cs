using System;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using Adamantium.Multiverse;

namespace Adamantium.Engine.EntityServices;

/// <summary>An output's frame stretched to the size it is shown at, with samples and a depth buffer of its own, to draw
/// over at full resolution. Used after the frame's rendering has ended, before it is submitted.</summary>
public sealed class OverlayFrame : IDisposable
{
    private readonly IGraphicsDevice device;
    private readonly BlitEffect effect;
    private RenderTargetGraphicsPresenter targets;

    public OverlayFrame(IGraphicsDevice device)
    {
        this.device = device ?? throw new ArgumentNullException(nameof(device));
        effect = new BlitEffect(device);
    }

    /// <summary>Stretches the frame of <paramref name="output"/> over a picture of <paramref name="size"/> and has
    /// <paramref name="draw"/> draw over it, the device's viewport and scissor the whole picture. Gives the picture,
    /// left drawn into as a frame is; the device's targets are the frame's again.</summary>
    public ITexture Draw(UniverseOutput output, OutputSize size, Action draw)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(draw);
        var presenter = output.Presenter;
        Fit(output, size);
        device.TransitionToShaderRead(presenter.RenderTarget);
        device.TransitionToRenderTarget(targets.RenderTarget);
        device.SetRenderTargets(targets.RenderTarget);
        device.SetDepthBuffer(targets.DepthBuffer);
        device.BeginRendering();
        try
        {
            device.SetViewports(new Viewport<float>(0, 0, size.Width, size.Height, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, (int)size.Width, (int)size.Height));
            effect.Source.SetResource(presenter.RenderTarget.ResolveTexture);
            effect.SourceSampler.SetResource(SamplerStates.LinearClampToEdge);
            effect.Part.SetValue(new Vector4F(0, 0, 1, 1));
            effect.Place.SetValue(new Vector4F(-1, -1, 2, 2));
            device.DrawOverTarget(effect.BlitDrawPass, ColorBlendEquations.Opaque);
            draw();
        }
        finally
        {
            device.SuspendRendering();
            device.SetRenderTargets(presenter.RenderTarget);
            device.SetDepthBuffer(presenter.DepthBuffer);
            device.SetViewports(output.Viewport);
            device.SetScissors(output.Scissor);
        }

        return targets.ResolveTexture;
    }

    /// <summary>Lets go of the picture, once the frames in flight are done with it.</summary>
    public void Dispose()
    {
        ReleaseTargets();
        device.AddToDeferDisposeQueue(effect);
    }

    private void Fit(UniverseOutput output, OutputSize size)
    {
        if (targets != null && targets.Width == size.Width && targets.Height == size.Height
            && targets.MSAALevel == output.Presenter.MSAALevel)
        {
            return;
        }

        ReleaseTargets();
        var parameters = output.Description.ToPresentationParameters();
        parameters.Width = size.Width;
        parameters.Height = size.Height;
        targets = new RenderTargetGraphicsPresenter(device, parameters, "Overlay frame");
    }

    private void ReleaseTargets()
    {
        if (targets != null)
        {
            device.AddToDeferDisposeQueue(targets);
            targets = null;
        }
    }
}
