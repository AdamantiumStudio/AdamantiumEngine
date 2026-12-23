using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

// The scene drawn by rays in place of the lit passes, for a view set to ViewDisplay.RayTraced.
public partial class ForwardPlusRenderingProcessor
{
    private RayTracedView rayTracedView;
    // Whether the view being drawn is drawn by rays.
    private bool tracesRays;

    /// <summary>How many frames the picture of a view drawn by rays is the mean of, up to a few thousand; none for a
    /// view drawn another way.</summary>
    public int RayTracedFrames { get; private set; }

    // Takes the way the view is drawn for the frame; one no longer drawn by rays keeps no picture of theirs.
    private void ChooseRays()
    {
        tracesRays = !capturing && Display == ViewDisplay.RayTraced && GraphicsDevice.MainDevice.IsRayTracingEnabled;
        if (tracesRays)
        {
            rayTracedView ??= new RayTracedView(GraphicsDevice);
        }
        else if (!capturing)
        {
            rayTracedView?.LetGoOfPicture();
        }
    }

    // A mesh drawn as it stands and tested against the depth like any other; the rest is left to the usual passes.
    private static bool CanBeTraced(MeshData data) =>
        data is { IsWireFrame: false, TopologyOverride: null, DepthTestEnabled: true, DepthWriteEnabled: true }
        && data.ResolveVertexType() == typeof(MeshVertex);

    // Puts a copy among those the rays meet, seen by the camera or not. False for one they cannot.
    private bool AddForRays(MeshData data, Material material, in Matrix4x4F world)
    {
        var geometry = geometryCache.GetOrCreate(data.Mesh, typeof(MeshVertex));
        if (!geometry.PrepareRays(GraphicsDevice))
        {
            return false;
        }

        var albedo = AlbedoOf(material, material?.AlphaMode ?? AlphaMode.Opaque);
        var copy = CopyOf(material, world, albedo, AlphaCutoffOf(material), 0, 0);
        rayTracedView.Add(geometry, copy, material, CulledTurnOf(MeshRenderExtensions.CullModeOf(material, world)));
        return true;
    }

    // What the rays see round the scene is what lights the PBR surfaces of the usual passes: the skybox at its
    // strength, or a white cube in the ambient light's color.
    private int DrawByRays() =>
        rayTracedView.Draw(ActiveCamera, ViewLights, frameLights.AsSpan(0, (int)ViewLights.Count),
            background.Skybox ?? background.EnvironmentReflection, ViewEnvironment.Intensity, background.SkyFromWorld);

    // Counts the frame in the picture and asks for the next: a still scene asks for none, and the picture is not clear
    // yet.
    private void EndRays()
    {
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
