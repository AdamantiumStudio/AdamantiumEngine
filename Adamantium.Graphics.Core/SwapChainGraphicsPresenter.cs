using System;
using Adamantium.Graphics.Core.Presentation;
using Serilog;

namespace Adamantium.Graphics.Core;

/// <summary>Shows frames in a window through the back end's own swapchain; each back end derives its own, made by
/// <see cref="IGraphicsDevice.CreateSwapChainPresenter"/>.</summary>
public abstract class SwapChainGraphicsPresenter : GraphicsPresenter
{
    private bool _rebuildFailing;

    protected SwapChainGraphicsPresenter(IGraphicsDevice graphicsDevice, PresentationParameters description,
        string name = "") : base(graphicsDevice, description, name)
    {
    }

    public bool ComposesWithAlpha { get; protected set; }

    public override bool NeedsRebuild
    {
        get
        {
            var current = SurfaceSize;

            // A window collapsed to nothing has no size to match; rebuilding into a zero extent is invalid.
            if (current.Width == 0 || current.Height == 0) return false;

            return current.Width != Description.Width || current.Height != Description.Height;
        }
    }

    /// <summary>Takes the new parameters, rebuilding the images only when the cheaper way cannot.</summary>
    public override bool Resize(PresentationParameters parameters)
    {
        if (!base.Resize(parameters))
        {
            return false;
        }

        if (TryUpdateWithoutRebuild())
        {
            return true;
        }

        try
        {
            Rebuild();
        }
        catch (Exception ex)
        {
            if (!_rebuildFailing)
            {
                Log.Logger.Error($"Swapchain rebuild failed; frames are skipped until a rebuild succeeds: {ex}");
            }

            _rebuildFailing = true;
            CanPresent = false;
            LastPresenterState = PresenterState.OutOfDate;
            return false;
        }

        if (_rebuildFailing)
        {
            Log.Logger.Information("Swapchain rebuild succeeded after failing; drawing again.");
        }

        _rebuildFailing = false;
        return true;
    }

    /// <summary>Applies the description as it now is without new images; false when only a rebuild can.</summary>
    protected virtual bool TryUpdateWithoutRebuild() => false;

    /// <summary>Makes the swapchain's images and the frame surfaces again for the description as it now is.</summary>
    protected abstract void Rebuild();

    /// <summary>Makes one render target per frame copy at the presenter's size.</summary>
    protected void CreateRenderTarget()
    {
        renderTargets = new IRenderTarget[FrameCopies];
        for (var i = 0; i < renderTargets.Length; i++)
        {
            renderTargets[i] = ToDispose(GraphicsDevice.CreateRenderTarget(Width, Height, MSAALevel, SurfaceFormat,
                name: $"{Name}+RenderTarget{i}"));
        }
    }
}
