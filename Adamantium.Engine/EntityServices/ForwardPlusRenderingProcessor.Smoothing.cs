using System;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.Engine.EntityServices;

// A scene drawn with one sample a pixel into a target and a depth of its own, beside the output's frame, which has
// samples for what is drawn over the scene; smoothed by the frames before it when it is to be (FrameSmoothing).
public partial class ForwardPlusRenderingProcessor
{
    // How many frames a picture is gathered from till it changes no more to the eye.
    private const int FramesToSettle = 32;

    private FrameSmoothing smoothing;
    // The scene index's changes the last picture was gathered with.
    private long smoothedChanges;

    /// <summary>How the edges in the scene are smoothed.</summary>
    public AntiAliasing AntiAliasing { get; set; } = AntiAliasing.Multisampled;

    /// <summary>Which of the frames gathered into a smooth picture the one being drawn is, from 1 on; 0 for a frame
    /// that is whole by itself. What is dithered is to be so another way in each.</summary>
    protected uint GatheredFrame => GathersFrames ? smoothing.Frame + 1 : 0;

    // By rays it is smooth already: they go through all of a pixel.
    private bool IsSceneOfOneSample =>
        highDynamicRange && AntiAliasing != AntiAliasing.Multisampled && Display != ViewDisplay.RayTraced;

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
        smoothing.Fit(Window.Presenter.RenderTarget.Width, Window.Presenter.RenderTarget.Height, Window.DepthFormat);
        return smoothing;
    }

    private void EnterSceneOfOneSample()
    {
        EnsureSceneLight(GraphicsDevice.CurrentRenderTarget, MSAALevel.None);
        FitSmoothing();
        if (AntiAliasing == AntiAliasing.Temporal)
        {
            smoothing.Shift(Window.Camera);
        }
        else
        {
            smoothing.Forget();
        }

        smoothing.Begin(sceneLight, Window.Viewport, Window.Scissor);
        sceneLightEntered = true;
    }

    private void LeaveSceneOfOneSample()
    {
        smoothing.End(Window.Camera);
        if (AntiAliasing == AntiAliasing.Temporal)
        {
            AskForFramesToGather();
            smoothing.Gather(sceneLight, ShownBrighter);
            smoothing.DrawOver(sceneLight, Window.Viewport, Window.Scissor, DrawLast);
        }

        SpreadGlow();
        ToneMapSceneLight();
        smoothing.GiveDepth();
    }

    // In a world drawn on change alone the frames that smooth what changed are asked for, anew at each change and no
    // more, so that a scene at rest rests.
    private void AskForFramesToGather()
    {
        var changes = Scene?.Index?.Changes ?? 0;
        if (changes != smoothedChanges || smoothing.IsSeenAnew)
        {
            AskForFrames(FramesToSettle);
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

        smoothing.BeginMotion(Window.Viewport, Window.Scissor);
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

    // By the device that made it, which may no longer be the processor's.
    private void ReleaseSmoothing()
    {
        smoothing?.LetGo();
        smoothing = null;
    }
}
