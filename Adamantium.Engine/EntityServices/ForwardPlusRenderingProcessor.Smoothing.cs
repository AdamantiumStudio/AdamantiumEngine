using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.Engine.EntityServices;

// A scene drawn with one sample a pixel into a target and a depth of its own, beside the output's frame, which has
// samples for what is drawn over the scene; smoothed by the frames before it when it is to be (FrameSmoothing). It
// has that target whether or not it is of high dynamic range: one that is not is drawn in the output's own format,
// in the screen's colors as into the output's frame, and laid over that as it is.
public partial class ForwardPlusRenderingProcessor
{
    private const float LeastSceneShare = 0.25f;

    private readonly Dictionary<SamplerState, SamplerState> finerSamplers = [];
    private float finerSamplersShare;
    private FrameSmoothing smoothing;
    private IRenderTarget sceneColors;
    // The scene index's changes the last picture was gathered with.
    private long smoothedChanges;

    /// <summary>How the edges in the scene are smoothed.</summary>
    public AntiAliasing AntiAliasing { get; set; } = AntiAliasing.Multisampled;

    /// <summary>With how many of the frame's pixels a side the scene is drawn, as a share, when it is smoothed by the
    /// frames before it (<see cref="AntiAliasing"/>): they fill in the rest. What is drawn over it has
    /// all of them.</summary>
    public float SceneShare { get; set; } = 1;

    /// <summary>The part of its target the scene is drawn into. Known once <see cref="PreRender"/> is done.</summary>
    protected Viewport<float> SceneViewport
    {
        get
        {
            var viewport = Window.Viewport;
            var share = SharesDrawn;
            return new Viewport<float>(viewport.X * share.X, viewport.Y * share.Y, viewport.Width * share.X,
                viewport.Height * share.Y, viewport.MinDepth, viewport.MaxDepth);
        }
    }

    /// <summary>Which of the frames gathered into a smooth picture the one being drawn is, from 1 on; 0 for a frame
    /// that is whole by itself. What is dithered is to be so another way in each.</summary>
    protected uint GatheredFrame => GathersFrames ? smoothing.Frame + 1 : 0;

    // By rays it is smooth already: they go through all of a pixel.
    private bool IsSceneOfOneSample =>
        AntiAliasing != AntiAliasing.Multisampled && Display != ViewDisplay.RayTraced;

    /// <summary>The share of the frame's pixels a side the scene is drawn with now.</summary>
    protected float ShareDrawn => IsSceneOfOneSample && AntiAliasing == AntiAliasing.Temporal
        ? Math.Clamp(SceneShare, LeastSceneShare, 1)
        : 1;

    private bool GathersFrames => smoothing is { IsDrawnInto: true } && AntiAliasing == AntiAliasing.Temporal;

    /// <summary>The depth the frame's scene will be drawn into; null for none. Known once <see cref="PreRender"/> is
    /// done. </summary>
    protected IDepthStencilBuffer SceneDepthBuffer => prepared && IsSceneOfOneSample
        ? FitSmoothing().Depth
        : GraphicsDevice.CurrentDepthStencilBuffer;

    /// <summary>What a derived processor draws last, over the whole scene, tested against its depth: what is too quick
    /// or too thin for a picture gathered from many frames to hold, such as rain. Gives the draw calls it
    /// made.</summary>
    protected virtual int DrawOverScene() => 0;

    /// <summary>What the view goes along with where that moves through the world by itself, as the ground of a planet
    /// does; null for the world. In a picture gathered from many frames all that stands on it is looked up where it was
    /// then.</summary>
    protected virtual Entity GroundUnderView => null;

    /// <summary>Whether anything a derived processor drew into the scene its own way moved by itself since the frame
    /// before, as leaves in the wind do.</summary>
    protected virtual bool HasOwnMotion => false;

    /// <summary>Draws how far that went on the screen, over the scene's depth, which it is to leave as it is: a pixel
    /// takes what <c>MotionBetween</c> of ScreenMotion.fxh gives. Only for a picture gathered from many frames. Gives
    /// the draw calls it made.</summary>
    protected virtual int DrawOwnMotion(in ViewMotion motion) => 0;

    private FrameSmoothing FitSmoothing()
    {
        smoothing ??= new FrameSmoothing(GraphicsDevice);
        var target = Window.Presenter.RenderTarget;
        smoothing.Fit(new Size<uint>(PixelsDrawn(target.Width), PixelsDrawn(target.Height)),
            new Size<uint>(target.Width, target.Height), Window.DepthFormat,
            highDynamicRange ? PixelFormat.R16G16B16A16_SFLOAT : target.Description.Format);
        return smoothing;
    }

    /// <summary><paramref name="sampler"/>, reading textures as finely as the whole frame shows them when the scene is
    /// drawn with fewer pixels.</summary>
    protected SamplerState SceneSampler(SamplerState sampler)
    {
        var share = ShareDrawn;
        if (share >= 1)
        {
            return sampler;
        }

        if (share != finerSamplersShare)
        {
            finerSamplers.Clear();
            finerSamplersShare = share;
        }

        if (!finerSamplers.TryGetValue(sampler, out var finer))
        {
            finer = SamplerState.New(sampler.Name, sampler.Description with { MipLodBias = MathF.Log2(share) });
            finerSamplers[sampler] = finer;
        }

        return finer;
    }

    private uint PixelsDrawn(uint side) => Math.Max(1, (uint)MathF.Round(side * ShareDrawn));

    // Of whole pixels along each side, which are not quite the share asked for.
    private Vector2F SharesDrawn
    {
        get
        {
            var target = Window.Presenter.RenderTarget;
            return new Vector2F((float)PixelsDrawn(target.Width) / target.Width,
                (float)PixelsDrawn(target.Height) / target.Height);
        }
    }

    private Rectangle<int> SceneScissor
    {
        get
        {
            var scissor = Window.Scissor;
            var share = SharesDrawn;
            return new Rectangle<int>((int)(scissor.X * share.X), (int)(scissor.Y * share.Y),
                (int)MathF.Round(scissor.Width * share.X), (int)MathF.Round(scissor.Height * share.Y));
        }
    }

    private void EnterSceneOfOneSample()
    {
        if (highDynamicRange)
        {
            ReleaseSceneColors();
            EnsureSceneLight(GraphicsDevice.CurrentRenderTarget, MSAALevel.None);
        }
        else
        {
            ReleaseSceneLight();
            EnsureSceneColors(GraphicsDevice.CurrentRenderTarget);
        }

        FitSmoothing();
        if (AntiAliasing == AntiAliasing.Temporal)
        {
            smoothing.Shift(Window.Camera, GroundUnderView);
        }
        else
        {
            smoothing.Forget();
        }

        smoothing.Begin(smoothing.LightFor(SceneOfOneSample), SceneViewport, SceneScissor);
        sceneLightEntered = true;
    }

    private void LeaveSceneOfOneSample()
    {
        smoothing.End(Window.Camera);
        if (AntiAliasing == AntiAliasing.Temporal)
        {
            AskForFramesToGather();
            smoothing.Gather(smoothing.LightFor(SceneOfOneSample), ShownBrighter);
            smoothing.DrawOver(SceneOfOneSample, Window.Viewport, Window.Scissor, DrawLast);
        }

        if (highDynamicRange)
        {
            SpreadGlow();
            ToneMapSceneLight();
        }
        else
        {
            toneMapEffect.SceneLight.SetValue(
                GraphicsDevice.MainDevice.DescriptorManager.TextureIndex(sceneColors));
            DrawOverTarget(toneMapEffect.ToneMapPlainFramePass, ColorBlendEquations.Premultiplied);
        }

        smoothing.GiveDepth();
    }

    // In a world drawn on change alone the frames that smooth what changed are asked for, anew at each change and no
    // more, so that a scene at rest rests.
    private void AskForFramesToGather()
    {
        var changes = Scene?.Index?.Changes ?? 0;
        if (changes != smoothedChanges || smoothing.IsSeenAnew)
        {
            AskForFrames(smoothing.FramesToSettle);
        }

        smoothedChanges = changes;
    }

    // Over all else, the see-through surfaces too: they add their light to what is drawn, before the glow.
    private void DrawLast()
    {
        var camera = Window.Camera;
        try
        {
            DrawCalls += DrawOverScene();
            DrawCalls += particles.Draw(camera.ViewMatrix, camera.ViewProjectionMatrix, cameraPosition);
            DrawCalls += visualEffects.Draw(camera.ViewProjectionMatrix, cameraPosition);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Drawing what is over the scene failed");
        }
    }

    // Where what moves by itself went, for the frames before to be looked up there. The rendering of the scene ends
    // with it: nothing more is drawn into the frame before it is gathered.
    private void DrawMotion()
    {
        var count = 0;
        foreach (var group in groupsDrawn)
        {
            smoothing.TakeCopies(group);
            count += group.Instances.Count;
        }

        var hasMovedCopies = smoothing.FindMotion(Window.Camera);
        if (!smoothing.HasPicture || (!hasMovedCopies && !HasOwnMotion))
        {
            return;
        }

        smoothing.BeginMotion(SceneViewport, SceneScissor);
        try
        {
            if (hasMovedCopies)
            {
                DrawMotionOfCopies();
            }

            DrawCalls += DrawOwnMotion(smoothing.MotionOf(Window.Camera));
        }
        finally
        {
            GraphicsDevice.EndRendering();
        }
    }

    private void DrawMotionOfCopies()
    {
        effect.PreviousWorlds.SetValue(GraphicsDevice.UploadFrameData(smoothing.PreviousWorlds));
        effect.PreviousViewProjection.SetValue(smoothing.PreviousViewProjection);
        effect.SteadyViewProjection.SetValue(smoothing.ViewProjection);
        effect.Moves.SetValue(GraphicsDevice.UploadFrameData(smoothing.Moves));
        foreach (var group in groupsDrawn)
        {
            if (group.Key.DepthWrite && smoothing.IsAnyMoved((int)group.First, group.Instances.Count))
            {
                DrawMotionOf(group);
            }
        }
    }

    private void DrawMotionOf(MeshDrawGroup group)
    {
        var state = group.Key.State;
        effect.InstanceBase.SetValue(group.First);
        var isSkinned = group.Instances[0].PaletteCount > 0;
        (isSkinned ? effect.ForwardPlusSkinnedMovedPass : effect.ForwardPlusMovedPass).Apply();
        group.Key.Geometry.Draw(GraphicsDevice,
            new RenderState(state.WireFrame, state.CullMode, true, false, state.TopologyOverride),
            (uint)group.Instances.Count);
    }

    private IRenderTarget SceneOfOneSample => highDynamicRange ? sceneLight : sceneColors;

    private void EnsureSceneColors(IRenderTarget output)
    {
        if (sceneColors is { IsDisposed: false } && sceneColors.Width == output.Width
            && sceneColors.Height == output.Height && sceneColors.Description.Format == output.Description.Format)
        {
            return;
        }

        ReleaseSceneColors();
        sceneColors = GraphicsDevice.CreateRenderTarget(output.Width, output.Height, MSAALevel.None,
            output.Description.Format, TextureUsage.Sampled, TextureLayout.ColorTarget, "Scene colors");
    }

    private void ReleaseSceneColors()
    {
        if (sceneColors is { IsDisposed: false })
        {
            sceneColors.GraphicsDevice.AddToDeferDisposeQueue(sceneColors);
        }

        sceneColors = null;
    }

    // By the device that made it, which may no longer be the processor's.
    private void ReleaseSmoothing()
    {
        smoothing?.LetGo();
        smoothing = null;
    }
}
