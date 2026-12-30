using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Managers;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.Engine.EntityServices;

// The shadows of the brightest directional light that casts them by maps: what stands in its way drawn from it, before
// the frame, into squares round the eye, each wider and coarser than the one before.
public partial class ForwardPlusRenderingProcessor
{
    // How many of the squares go over what is in view, the others all round the eye.
    private const int ShadowsInView = 2;

    // A square the eye has gone so great a part of its reach from is drawn anew at once.
    private const double ShadowGone = 0.08;

    // How far something moves, in texels of a square, before that is drawn anew at once: moved farther, it would be
    // shaded by where it was.
    private const double ShadowMoved = 0.25;

    // How far a light turns before its shadows turn with it, as a sine: they move by steps too small to see, and
    // stand still between.
    private const double ShadowTurn = 0.0004;

    // How far it turns before every square is drawn anew at once: the time of day set, not going by.
    private const double ShadowTurnAtOnce = 0.01;

    // How many times brighter than the next the light must be for its shadows to be whole.
    private const float ShadowBrighter = 2f;

    private static readonly RenderState ShadowState = new(false, CullMode.None, true, true, null);

    // Of the quality the maps are of; the views in use are made of it.
    private ShadowPlan shadowPlan;
    private ShadowView[] shadowViews = [];
    private readonly IRenderTarget[] shadowMaps = new IRenderTarget[ShadowPlan.MostSquares];
    private readonly ShadowCascade[] shadowCascades = new ShadowCascade[ShadowPlan.MostSquares];
    private readonly List<ShadowCaster> shadowCasters = [];

    // The boxes of the meshes in each square as it was last drawn.
    private readonly Dictionary<Entity, BoundingBox<double>>[] shadowBoxes = [new(), new(), new(), new()];
    private IDepthStencilBuffer shadowDepth;
    private Light shadowLight;
    private Vector3<double> shadowShines;
    private float shadowShare;
    private long shadowFrame;
    private int shadowFramesOwed;
    // The scene index's changes the last frame saw.
    private long shadowChanges;
    private ulong shadowAddress;
    private bool castingShadows;

    // A mesh that may cast a shadow in the frame, and the box it is in.
    private readonly record struct ShadowCaster(Entity Entity, MeshData Data, Material Material, in Matrix4x4F World,
        BoundingBox<double> Box);

    /// <summary>How good the shadows are that a directional light casts by maps in the view.</summary>
    public ShadowQuality ShadowQuality { get; set; } = ShadowQuality.High;

    /// <summary>How <paramref name="light"/> casts its shadows: when they are on, a directional one by maps where the
    /// device has no rays to find them by, and any other by rays.</summary>
    protected virtual LightShadows ShadowsOf(Light light)
    {
        if (!light.IsWithShadows)
            return LightShadows.None;

        return light.Type == LightType.Directional && !GraphicsDevice.MainDevice.IsRayTracingEnabled
            ? LightShadows.ByMaps
            : LightShadows.ByRays;
    }

    /// <summary>The directional light whose shadows the frame has by maps; null for none.</summary>
    protected Light ShadowLight => shadowLight;

    /// <summary>Readies what a derived processor draws its own way to be drawn into <paramref name="view"/> by
    /// <see cref="DrawShadowCasters"/>; outside rendering.</summary>
    protected virtual void PrepareShadowCasters(ShadowView view)
    {
    }

    /// <summary>What a derived processor draws its own way, drawn into <paramref name="view"/> to cast its shadow.
    /// </summary>
    protected virtual void DrawShadowCasters(ShadowView view)
    {
    }

    /// <summary>Asks for the next <paramref name="frames"/> frames in a world drawn on change alone: the wider squares
    /// are not drawn in every one.</summary>
    protected virtual void AskForFrames(int frames)
    {
    }

    /// <summary>Tells in <paramref name="shown"/>, made of <paramref name="light"/> for the view being drawn, of the
    /// shadows cast in it.</summary>
    protected void GiveShadow(Light light, ref ClusterLight shown)
    {
        if (shadowAddress == 0 || !ReferenceEquals(light, shadowLight))
            return;

        shown.Shadow = shadowAddress;
        shown.IsShaded |= ClusterLight.InShadow;
    }

    // Chooses the light and draws the squares due; outside rendering. A capture is lit with none.
    private void PrepareSunShadows(Camera camera)
    {
        shadowAddress = 0;
        TakeShadowPlan();
        var before = shadowLight;
        ChooseShadowLight();
        if (shadowLight == null)
        {
            shadowFramesOwed = 0;
            ReleaseShadowMaps();
            return;
        }

        var turned = Vector3<double>.Normalize(shadowLight.Direction.As<double>());
        if (!ReferenceEquals(before, shadowLight) || (turned - shadowShines).Length() > ShadowTurn)
            shadowShines = turned;

        if (!ReferenceEquals(before, shadowLight))
            ForgetShadows();

        try
        {
            DrawSunShadows(camera);
            var cascades = 0;
            foreach (var view in shadowViews)
            {
                if (view.IsDrawn)
                {
                    shadowCascades[cascades++] = view.ReadBy(camera.WorldPosition, camera.ViewMatrix,
                        GraphicsDevice.MainDevice.DescriptorManager.TextureIndex(shadowMaps[view.Number]));
                }
            }

            shadowAddress = GraphicsDevice.UploadFrameData<SunShadow>([
                new SunShadow
                {
                    Cascades = GraphicsDevice.UploadFrameData<ShadowCascade>(shadowCascades.AsSpan(0, cascades)),
                    Count = (uint)cascades,
                    Share = shadowShare,
                    IsPlain = shadowPlan.IsPlain ? 1u : 0u
                }
            ]);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Drawing the shadows of {Name} failed", shadowLight.Owner?.Name);
        }
        finally
        {
            shadowCasters.Clear();
        }
    }

    // The maps of another quality are of another size: they are made anew.
    private void TakeShadowPlan()
    {
        var plan = ShadowPlan.Of(ShadowQuality);
        if (ReferenceEquals(plan, shadowPlan))
            return;

        ReleaseShadowMaps();
        shadowPlan = plan;
        shadowViews = plan?.MakeViews() ?? [];
    }

    // The brightest there is; its shadows fade as another comes to shine as bright, before that one's take their place.
    private void ChooseShadowLight()
    {
        shadowLight = null;
        shadowShare = 0;
        if (shadowPlan == null || Display == ViewDisplay.RayTraced || Scene is not { } scene
            || !scene.Satellites.TryGet<LightManager>(out var manager))
            return;

        var brightest = 0f;
        var next = 0f;
        foreach (var light in manager.DirectionalLights)
        {
            if (!light.IsEnabled || light.Owner is not { Visible: true } || ShadowsOf(light) != LightShadows.ByMaps)
                continue;

            var bright = MathF.Max(light.Color.X, MathF.Max(light.Color.Y, light.Color.Z)) * light.Intensity;
            if (bright > brightest)
            {
                next = brightest;
                (shadowLight, brightest) = (light, bright);
            }
            else
            {
                next = MathF.Max(next, bright);
            }
        }

        if (shadowLight != null)
            shadowShare = next > 0 ? Math.Clamp((brightest / next - 1) / (ShadowBrighter - 1), 0, 1) : 1;
    }

    private void DrawSunShadows(Camera camera)
    {
        shadowFrame++;
        var skipped = false;
        CollectShadowCasters();
        foreach (var view in shadowViews)
        {
            var (around, reach) = ShadowPlaceOf(camera, view.Number);
            if (!IsShadowDue(view, camera, reach) && !HasAnyMovedIn(view))
            {
                skipped = true;
                continue;
            }

            EnsureShadowMap(view);
            view.Place(camera.WorldPosition, around, shadowShines, reach);
            DrawShadows(view);
            view.IsDrawn = true;
        }

        // What changed in this frame shows in those still to be drawn: till they are, frames are asked for, anew at
        // each change and no more, so that a scene at rest rests.
        var changes = Scene?.Index?.Changes ?? 0;
        var moved = changes != shadowChanges;
        shadowChanges = changes;
        if (!moved && shadowFramesOwed > 0)
        {
            shadowFramesOwed--;
        }
        else if (skipped)
        {
            shadowFramesOwed = shadowPlan.Turns[^1];
            AskForFrames(shadowFramesOwed);
        }
    }

    private bool IsShadowDue(ShadowView view, Camera camera, double reach)
    {
        if (!view.IsDrawn || Math.Abs(view.Reach - reach) > 1e-6 * reach)
            return true;

        var turns = shadowPlan.Turns[view.Number];
        return shadowFrame % turns == shadowPlan.Moments[view.Number]
            || view.OffFrom(camera.WorldPosition) > ShadowGone * reach
            || (view.Toward + shadowShines).Length() > ShadowTurnAtOnce;
    }

    // Whether a mesh there has moved since the square was drawn. One whole in a narrower square is shaded, and casts
    // its shadow, by that one.
    private bool HasAnyMovedIn(ShadowView view)
    {
        var least = ShadowMoved * 2 * view.Reach / view.Side;
        var boxes = shadowBoxes[view.Number];
        foreach (var caster in shadowCasters)
        {
            if (boxes.TryGetValue(caster.Entity, out var before)
                && ((caster.Box.Minimum - before.Minimum).Length() > least
                    || (caster.Box.Maximum - before.Maximum).Length() > least)
                && !shadowViews[view.Number - 1].Holds(caster.Box))
                return true;
        }

        return false;
    }

    // Where the square stands from the eye, and how far it reaches: round the ball that holds its part of the view,
    // the same size however the camera turns, or round the eye.
    private (Vector3<double> Around, double Reach) ShadowPlaceOf(Camera camera, int number)
    {
        var end = shadowPlan.Ends[number];
        var projection = camera.ProjectionMatrix;
        if (number >= ShadowsInView || projection.M44 != 0)
            return (Vector3<double>.Zero, end);

        double across = 1 / projection.M11;
        double down = 1 / projection.M22;
        var corner = across * across + down * down;
        var near = number == 0 ? 0 : shadowPlan.Ends[number - 1] * 0.8;
        var middle = Math.Min((near + end) / 2 * (1 + corner), end);
        var reach = Math.Sqrt((end - middle) * (end - middle) + end * end * corner);
        var view = camera.ViewMatrix;
        var forward = new Vector3<double>(view.M13, view.M23, view.M33);
        return (forward * middle, reach);
    }

    // Every mesh shown and shaded that has a place, whatever the camera sees of it: a see-through one lets the light
    // by.
    private void CollectShadowCasters()
    {
        shadowCasters.Clear();
        if (Scene?.Index is not { } index)
            return;

        foreach (var root in Entities)
        {
            walk.Push(new WalkStep(root, null, false));
            while (walk.Count > 0)
            {
                var step = walk.Pop();
                var entity = step.Entity;
                if (!entity.Visible)
                    continue;

                var display = step.Display;
                if (FollowsEditorDisplay
                    && entity.GetComponent<EditorDisplay>() is { IsEnabled: true } own
                    && own.Display != EntityDisplay.Inherited)
                    display = own;

                CollectShadowCaster(entity, display?.Display ?? EntityDisplay.AsView, index);
                foreach (var child in entity.Dependencies.AsSpan())
                {
                    if (child != null)
                        walk.Push(new WalkStep(child, display, false));
                }
            }
        }
    }

    private void CollectShadowCaster(Entity entity, EntityDisplay shown, SceneIndex index)
    {
        if (entity.GetComponent<MeshData>() is not { Mesh: not null, IsEnabled: true, IsDrawn: true } data
            || !Drawn(Display, shown).Shaded || !index.TryGetMeshBox(entity, out var box)
            || entity.Transform.GetMetadata(Window.Camera) is not { Enabled: true, Computed: true } placing)
            return;

        var material = entity.GetComponent<Material>();
        if (material?.AlphaMode != AlphaMode.Blend && !IsMaskedOut(material))
            shadowCasters.Add(new ShadowCaster(entity, data, material, placing.WorldMatrixF, box));
    }

    private void DrawShadows(ShadowView view)
    {
        PrepareShadowCasters(view);
        var device = GraphicsDevice;
        var target = shadowMaps[view.Number];
        var blended = device.ColorBlendEnabled;
        ActiveCamera = Window.Camera;
        castingShadows = true;
        device.BeginRendering(new RenderingDescription
        {
            Colors = new ReadOnlySpan<IRenderTarget>(in target),
            ColorLoad = LoadAction.Clear,
            ClearColor = Colors.Transparent,
            Depth = shadowDepth,
            DepthLoad = LoadAction.Clear
        });
        try
        {
            device.SetViewports(new Viewport<float>(0, 0, view.Side, view.Side, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, (int)view.Side, (int)view.Side));
            device.ColorBlendEnabled = false;
            DrawMeshShadows(view);
            DrawShadowCasters(view);
        }
        finally
        {
            castingShadows = false;
            ForgetFrame();
            device.ColorBlendEnabled = blended;
            device.EndRendering();
        }
    }

    private void DrawMeshShadows(ShadowView view)
    {
        var boxes = shadowBoxes[view.Number];
        boxes.Clear();
        foreach (var caster in shadowCasters)
        {
            if (!view.Sees(caster.Box))
                continue;

            boxes[caster.Entity] = caster.Box;
            Enqueue(caster.Entity, caster.Data, caster.Material, caster.World, false, false);
        }

        if (groupsDrawn.Count == 0)
            return;

        UploadInstances(GraphicsDevice.UploadFrameData<Matrix4x4F>(palettes.AsSpan(0, paletteMatrices)));
        effect.View.SetValue(view.View);
        effect.ViewProjection.SetValue(view.ViewProjection);
        effect.ShadowSetBack.SetValue(view.SetBack);
        effect.SampleType.SetResource(SamplerStates.AnisotropicRepeat);
        foreach (var group in groupsDrawn)
        {
            effect.InstanceBase.SetValue(group.First);
            ShadowPassOf(group.Key.Pass).Apply();
            group.Key.Geometry.Draw(GraphicsDevice, ShadowState, (uint)group.Instances.Count);
        }
    }

    private IEffectPass ShadowPassOf(IEffectPass pass)
    {
        if (pass == effect.PBRMaskedPass || pass == effect.ForwardPlusMaskedTexturedPass)
            return effect.ForwardPlusMaskedShadowPass;

        if (pass == effect.PBRSkinnedMaskedPass || pass == effect.ForwardPlusSkinnedMaskedTexturedPass)
            return effect.ForwardPlusSkinnedMaskedShadowPass;

        return DepthPassOf(pass) == effect.ForwardPlusSkinnedDepthPass
            ? effect.ForwardPlusSkinnedShadowPass
            : effect.ForwardPlusShadowPass;
    }

    private void EnsureShadowMap(ShadowView view)
    {
        shadowDepth ??= GraphicsDevice.CreateDepthBuffer(view.Side, view.Side, DepthFormat.Depth32Stencil8X24,
            MSAALevel.None, name: "Shadow depth");
        shadowMaps[view.Number] ??= GraphicsDevice.CreateRenderTarget(view.Side, view.Side, MSAALevel.None,
            PixelFormat.R32_SFLOAT, TextureUsage.Sampled, TextureLayout.ColorTarget, "Sun shadow");
    }

    private void ForgetShadows()
    {
        foreach (var view in shadowViews)
        {
            view.IsDrawn = false;
            shadowBoxes[view.Number].Clear();
        }
    }

    // By the device that made them, which may no longer be the processor's.
    private void ReleaseShadowMaps()
    {
        ForgetShadows();
        for (var i = 0; i < shadowMaps.Length; i++)
        {
            if (shadowMaps[i] is { IsDisposed: false } map)
                map.GraphicsDevice.AddToDeferDisposeQueue(map);

            shadowMaps[i] = null;
        }

        if (shadowDepth is { IsDisposed: false })
            shadowDepth.GraphicsDevice.AddToDeferDisposeQueue(shadowDepth);

        shadowDepth = null;
    }
}
