using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

// The scene drawn by rays in place of the lit passes, for a view set to ViewDisplay.RayTraced; in any other the
// shadows and reflections, found by rays ahead of the lit passes.
public partial class ForwardPlusRenderingProcessor
{
    // What the rays of the view meet.
    private TracedScene tracedScene;
    private RayTracedView rayTracedView;
    private TracedLight tracedLight;
    // Whether the view being drawn is drawn by rays, and whether it is drawn by the lit passes with what rays sent
    // ahead of them find.
    private bool tracesRays;
    private bool sendsRaysAhead;
    // Whether the frame's scene asks for reflections by rays, and which of them the surfaces in the view have.
    private bool mirrorsByRays;
    private ReflectionLevel reflectionsSeen;
    // How many lights of the view prepared last cast shadows.
    private int shadowsCast;

    /// <summary>How many frames the picture of a view drawn by rays is the mean of, up to a few thousand; none for a
    /// view drawn another way.</summary>
    public int RayTracedFrames { get; private set; }

    /// <summary>Whether the lights whose shadows are on cast them by rays in the view, where the device traces them;
    /// one set to <see cref="ViewDisplay.RayTraced"/> has the shadows of those lights either way.</summary>
    public bool CastsShadows { get; set; } = true;

    /// <summary>Which of the reflections a scene asks for the view has, where the device traces rays; one set to
    /// <see cref="ViewDisplay.RayTraced"/> mirrors everything either way.</summary>
    public ReflectionLevel ReflectionLevel { get; set; } = ReflectionLevel.SharpAndBlurred;

    private bool NeedsTracedScene => tracesRays || sendsRaysAhead;

    // Takes the way the view is drawn for the frame; one no longer drawn by rays keeps no picture of theirs. A capture
    // is lit with no shadows: it is seen from another place than the scene the rays of the frame meet.
    private void ChooseRays()
    {
        var canTrace = !capturing && GraphicsDevice.MainDevice.IsRayTracingEnabled;
        tracesRays = canTrace && Display == ViewDisplay.RayTraced;
        sendsRaysAhead = canTrace && !tracesRays && (shadowsCast > 0 || mirrorsByRays);
        reflectionsSeen = ReflectionLevel.Off;
        if (NeedsTracedScene)
        {
            tracedScene ??= new TracedScene(GraphicsDevice);
        }

        if (tracesRays)
        {
            rayTracedView ??= new RayTracedView(GraphicsDevice, tracedScene);
        }
        else if (!capturing)
        {
            rayTracedView?.LetGoOfPicture();
        }

        if (!capturing && !NeedsTracedScene)
        {
            tracedScene?.LetGoOfPosed();
        }
    }

    // Which of the view's lights that cast shadows the light is, from 1; 0 where it casts none, has them by maps, or
    // there are as many before it as can be. In the usual frame one that lights nothing of the view has shadows in
    // mirrors alone.
    private uint NumberShadows(Light light, Camera camera)
    {
        var shadows = ShadowsOf(light);
        if (shadows == LightShadows.None)
        {
            return 0;
        }

        // Drawn by rays, a view mirrors what is out of it too, and keeps no shares to have room for.
        if (Display == ViewDisplay.RayTraced)
        {
            return (uint)++shadowsCast;
        }

        if (!CastsShadows || shadows == LightShadows.ByMaps)
        {
            return 0;
        }

        var reached = new BoundingSphere<double>(light.Owner.Transform.WorldPosition.ToVector(), light.Range);
        if (light.Type != LightType.Directional && !camera.Sees(reached, camera.WorldPosition))
        {
            return mirrorsByRays ? TracedLight.ShadowsInMirrors : 0;
        }

        return shadowsCast < TracedLight.MostShadows ? (uint)++shadowsCast : 0;
    }

    // Builds what the rays meet and finds the shadows and what is mirrored: once the effect has all of the view.
    // In a view with nothing to take either no rays are sent.
    private void SendRaysAhead(ulong paletteAddress)
    {
        if (sendsRaysAhead)
        {
            tracedScene.LetGoOfUnwanted();
        }

        var reflections = mirrorsByRays ? reflectionsSeen : ReflectionLevel.Off;
        var hasSeeThrough = IsAnyMetByRays(weightedGroups);
        sendsRaysAhead = sendsRaysAhead && (reflections != ReflectionLevel.Off || shadowsCast > 0 &&
            (hasSeeThrough || IsAnyMetByRays(groupsDrawn)));
        if (!sendsRaysAhead)
        {
            tracedLight?.LetGo();
            return;
        }

        tracedLight ??= new TracedLight(GraphicsDevice, effect);
        tracedScene.Pose(paletteAddress);
        tracedScene.Build();
        tracedLight.Find(Window.Camera, tracedScene, ViewLights.ViewportRect, shadowsCast, reflections, hasSeeThrough);
    }

    // Which reflections a surface of that material may have somewhere: what a smooth one mirrors, or one that is seen
    // through, is never blurred.
    private ReflectionLevel ReflectionsOf(Material material)
    {
        if (material is not { Lighting: LightingModel.PBR })
        {
            return ReflectionLevel.Off;
        }

        var isBlurred = ReflectionLevel == ReflectionLevel.SharpAndBlurred && material.AlphaMode != AlphaMode.Blend &&
            material.RoughnessFactor > TracedLight.SharpMirror;
        var level = isBlurred ? ReflectionLevel.SharpAndBlurred : ReflectionLevel.Sharp;
        var isSmoothEnough = material.RoughnessFactor < TracedLight.GetRoughestMirror(level) ||
            material.MetallicRoughnessTexture != null;
        return isSmoothEnough ? level : ReflectionLevel.Off;
    }

    // Notes that a surface of that material is in the view.
    private void SeeReflectionsOf(Material material)
    {
        var its = ReflectionsOf(material);
        reflectionsSeen = its > reflectionsSeen ? its : reflectionsSeen;
    }

    private static bool IsAnyMetByRays(List<MeshDrawGroup> groups)
    {
        foreach (var group in groups)
        {
            if (group.Key.IsMetByRays)
            {
                return true;
            }
        }

        return false;
    }

    // A mesh drawn as it stands and tested against the depth like any other; the rest is left to the usual passes.
    private static bool CanBeTraced(MeshData data) =>
        data is { IsWireFrame: false, TopologyOverride: null, DepthTestEnabled: true, DepthWriteEnabled: true };

    // Puts a copy among those the rays meet, seen by the camera or not. False for one they cannot. With no skin even a
    // mesh made for one is drawn as it was bound.
    private bool AddForRays(Entity entity, MeshData data, Material material, in Matrix4x4F world)
    {
        var skin = Skin.DrawnOn(entity);
        var isBent = skin != null;
        var geometry = geometryCache.GetOrCreate(data.Mesh, isBent ? typeof(SkinnedMeshVertex) : typeof(MeshVertex));
        if (isBent ? !geometry.PrepareRayCorners(GraphicsDevice) : !geometry.PrepareRays(GraphicsDevice))
        {
            return false;
        }

        var albedo = AlbedoOf(material, material?.AlphaMode ?? AlphaMode.Opaque);
        var (first, count) = isBent ? PaletteOf(skin, world) : default;
        var copy = CopyOf(material, world, albedo, AlphaCutoffOf(material), first, count);
        var culledTurn = CulledTurnOf(MeshRenderExtensions.CullModeOf(material, world));
        if (isBent)
        {
            tracedScene.AddSkinned(entity, geometry, skin, copy, material, culledTurn);
        }
        else
        {
            tracedScene.Add(entity, geometry, copy, material, culledTurn);
        }

        return true;
    }

    // What the rays see round the scene is what lights the PBR surfaces of the usual passes: the skybox at its
    // strength, or a white cube in the ambient light's color.
    private int DrawByRays(ulong paletteAddress) =>
        rayTracedView.Draw(palettes.AsSpan(0, paletteMatrices), paletteAddress, ActiveCamera, ViewLights,
            frameLights.AsSpan(0, (int)ViewLights.Count), background.Skybox ?? background.EnvironmentReflection,
            ViewEnvironment.Intensity, background.SkyFromWorld, ShownBrighter);

    // Counts the frame in the picture and asks for the next: a still scene asks for none, and the picture is not clear
    // yet.
    private void EndRays()
    {
        if (sendsRaysAhead)
        {
            sendsRaysAhead = false;
            tracedScene.KeepPoses();
        }

        if (!tracesRays)
        {
            RayTracedFrames = 0;
            return;
        }

        tracesRays = false;
        var isClearing = rayTracedView.EndFrame();
        RayTracedFrames = rayTracedView.Frames;
        if (isClearing)
        {
            Window.Invalidate();
        }
    }
}
