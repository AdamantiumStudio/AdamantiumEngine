using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Multiverse;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.Engine.EntityServices;

/// <summary>Plays the animations of the scenes shown and updates their cameras, then places what is in those scenes for
/// the cameras looking at them. Made after the <see cref="InputService"/>, where there is one, it shows the input of the
/// same frame.</summary>
public class TransformService : EntityService
{
    private IUniverse universe;
    private IUniverseWatcher frames;
    private readonly List<Viewpoint> viewpoints = [];
    private int viewpointCount;
    private readonly Vector3F[] corners = new Vector3F[8];
    private readonly List<(Entity Entity, Mesh Mesh, Skin Skin)> skins = [];
    private bool worldMoved;
    private SceneIndex index;
    private readonly List<Scene> shownScenes = [];
    private readonly List<Camera> currentCameras = [];

    public Boolean IsPaused { get; set; }

    public TransformService(EntityWorld world)
        : base(world)
    {
            
    }

    public override bool IsUpdateService => true;
    public override bool IsRenderingService => false;
    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public override void Initialize()
    {
        universe = EntityWorld.Satellites.Get<IUniverse>();
        frames = EntityWorld.Satellites.Get<IUniverseWatcher>();
    }

    // Each scene a visible output shows, for the cameras of the outputs showing it; a scene nobody sees waits.
    public override void Update(AppTime appTime) => UpdateShownScenes(appTime, runs: true);

    // What the game moved since the last frame placed where it is now, no time gone by.
    public override void UpdateAtBreakpoint() => UpdateShownScenes(default, runs: false);

    private void UpdateShownScenes(AppTime appTime, bool runs)
    {
        universe.CollectShownScenes(shownScenes);
        if (runs)
        {
            PlayAnimations(appTime);
        }

        UpdateCurrentCameras(appTime, runs);
        UpdateIdleCameras(appTime);
        foreach (var scene in shownScenes)
        {
            UpdateScene(scene);
        }

        shownScenes.Clear();
        currentCameras.Clear();
    }

    private void PlayAnimations(AppTime appTime)
    {
        // Before the cameras: one may ride on, or look at, what an animation moves.
        foreach (var scene in shownScenes)
        {
            try
            {
                foreach (var animation in scene.Components.Of<AnimationComponent>())
                {
                    animation.Update(appTime);
                }
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Playing the animations of the scene {Scene} failed", scene.Name);
            }
        }
    }

    private void UpdateCurrentCameras(AppTime appTime, bool runs)
    {
        universe.CollectCurrentCameras(currentCameras);
        foreach (var camera in currentCameras)
        {
            camera.Update(appTime);
            if (runs)
            {
                TakeOffWhenLeaving(camera);
            }
        }
    }

    private void UpdateIdleCameras(AppTime appTime)
    {
        // One no output looks through may be traveling to its subject.
        foreach (var scene in shownScenes)
        {
            var cameras = scene.Cameras;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (cameras[i].GetComponent<Camera>() is { } camera && !currentCameras.Contains(camera))
                {
                    camera.Update(appTime);
                }
            }
        }
    }

    private void TakeOffWhenLeaving(CameraBase camera)
    {
        // Sent off from what it followed; a free one put under an entity stays there and goes with it.
        var entity = camera.Owner;
        if (entity?.Owner == null || !camera.LeavesHost) return;

        var scene = entity.Scene;
        entity.Transform.Position = entity.Transform.WorldPosition;
        EntityWorld.EntityManager.RemoveOwner(entity);
        EntityWorld.EntityManager.AddEntity(entity, scene);
    }

    private void UpdateScene(Scene scene)
    {
        try
        {
            CollectViewpoints(scene);
            worldMoved = false;
            skins.Clear();
            index = scene.Index;
            index.BeginFrame();
            foreach (var entity in scene.RootEntities)
            {
                Transform(entity);
            }

            IndexSkins();
            index.EndFrame();
            InvalidateWhatMoved();
        }
        catch (Exception ex)
        {
            Log.Logger.Error(ex, "Transform update of the scene {Scene} failed", scene.Name);
        }
        finally
        {
            ForgetViewpoints();
            index = null;
        }
    }
        
    private void Transform(Entity entity)
    {
        entity.TraverseInDepth(current =>
        {
            // First, so a shape made again this frame gets its collider placed in the same pass.
            current.GetComponent<ProceduralShape>()?.RebuildWhenChanged();

            var transform = current.Transform;
            var dirty = transform.IsWorldDirty;
            var ownViewpoint = dirty ? ViewpointOf(current) : null;
            if (ownViewpoint != null)
            {
                ownViewpoint.Moved = true;
            }

            if (dirty)
            {
                transform.ForgetComputedMetadata();
            }

            Collider[] colliders = null;

            for (int v = 0; v < viewpointCount; v++)
            {
                var viewpoint = viewpoints[v];
                var camera = viewpoint.Camera;
                if (camera.Owner == current)
                {
                    continue;
                }

                var metadata = transform.GetMetadata(camera);
                // Only when an input to the world matrix changed - the node or its parent, the camera position -
                // so a static scene skips the pass. World position: a parented camera's local offset barely changes.
                if (!dirty && metadata.Computed
                    && metadata.LastCameraPosition == viewpoint.Position)
                {
                    continue;
                }

                // The owner's world for THIS camera, computed already (the walk is top-down) - composed afresh for the
                // camera's own entity, which its camera's walk passes by; none for a root.
                var parentWorld = current.Owner?.Transform?.GetWorldPose(camera);
                transform.CalculateFinalTransform(camera, parentWorld, viewpoint.Position);
                if (!dirty)
                {
                    viewpoint.Moved = true;
                }
                else if (ownViewpoint == null)
                {
                    worldMoved = true;
                }

                // Collider bounds ride the same world matrix, so refresh them exactly when it was recomputed (fetch the
                // list lazily so a fully-static node allocates nothing).
                colliders ??= current.GetComponents<Collider>();
                for (int i = 0; i < colliders.Length; ++i)
                {
                    colliders[i].UpdateForCamera(camera);
                }
            }

            transform.IsWorldDirty = false;
            Index(current, dirty);
            // A moved node changes its children's parent-world, so dirty them for this same top-down pass (a camera move
            // needs no propagation - every node detects that independently above).
            if (dirty)
            {
                var children = current.Dependencies.AsSpan();
                for (int i = 0; i < children.Length; ++i)
                {
                    var childTransform = children[i]?.Transform;
                    if (childTransform != null)
                    {
                        childTransform.IsWorldDirty = true;
                    }
                }
            }
        });
    }

    private void Index(Entity entity, bool changed)
    {
        var mesh = entity.GetComponent<MeshData>()?.Mesh;
        if (mesh == null || !mesh.HasPoints)
        {
            return;
        }

        var skin = Skin.DrawnOn(entity);
        if (skin != null)
        {
            skins.Add((entity, mesh, skin));
            return;
        }

        if (!changed && index.IsCurrent(entity, mesh))
        {
            index.MarkSeen(entity);
            return;
        }

        var camera = CameraFor(entity);
        if (camera == null)
        {
            return;
        }

        // The corners turned and scaled about the entity's origin, then moved to where it stands: the index is in
        // double.
        var world = entity.Transform.GetMetadata(camera).World;
        var linear = world.Linear;
        mesh.Bounds.ToBoundingBox().As<float>().GetCorners(corners);
        var turned = Vector3<double>.TransformNormal(corners[0].As<double>(), linear);
        var box = new BoundingBox<double>(turned, turned);
        for (int i = 1; i < corners.Length; i++)
        {
            turned = Vector3<double>.TransformNormal(corners[i].As<double>(), linear);
            box.Minimum = Vector3<double>.Min(box.Minimum, turned);
            box.Maximum = Vector3<double>.Max(box.Maximum, turned);
        }

        var origin = world.Position.ToVector();
        index.Place(entity, mesh, new BoundingBox<double>(box.Minimum + origin, box.Maximum + origin));
    }

    private void CollectViewpoints(Scene scene)
    {
        viewpointCount = 0;
        var outputs = universe.Outputs;
        for (int i = 0; i < outputs.Count; i++)
        {
            var output = outputs[i];
            var camera = output.Camera;
            if (!output.IsVisible || camera == null || output.Scene != scene)
            {
                continue;
            }

            var viewpoint = ViewpointOf(camera);
            if (viewpoint == null)
            {
                if (viewpointCount == viewpoints.Count)
                {
                    viewpoints.Add(new Viewpoint());
                }

                viewpoint = viewpoints[viewpointCount++];
                viewpoint.Camera = camera;
                viewpoint.Position = camera.WorldPosition;
                viewpoint.Moved = false;
            }

            viewpoint.Outputs.Add(output);
        }
    }

    private Viewpoint ViewpointOf(Camera camera)
    {
        for (int v = 0; v < viewpointCount; v++)
        {
            if (viewpoints[v].Camera == camera)
            {
                return viewpoints[v];
            }
        }

        return null;
    }

    private Viewpoint ViewpointOf(Entity entity)
    {
        var camera = entity.GetComponent<Camera>();
        return camera != null ? ViewpointOf(camera) : null;
    }

    private void InvalidateWhatMoved()
    {
        if (worldMoved)
        {
            frames.Watch();
            return;
        }

        for (int v = 0; v < viewpointCount; v++)
        {
            if (!viewpoints[v].Moved) continue;

            foreach (var output in viewpoints[v].Outputs)
            {
                frames.Invalidate(output);
            }
        }
    }

    private void ForgetViewpoints()
    {
        foreach (var viewpoint in viewpoints)
        {
            viewpoint.Camera = null;
            viewpoint.Moved = false;
            viewpoint.Outputs.Clear();
        }

        viewpointCount = 0;
    }

    private void IndexSkins()
    {
        foreach (var (entity, mesh, skin) in skins)
        {
            var camera = CameraFor(entity);
            if (camera != null)
            {
                index.Place(entity, mesh, skin.WorldBounds(mesh, camera), bent: true);
            }
        }

        skins.Clear();
    }

    private Camera CameraFor(Entity entity)
    {
        for (int v = 0; v < viewpointCount; v++)
        {
            if (viewpoints[v].Camera.Owner != entity)
            {
                return viewpoints[v].Camera;
            }
        }

        return null;
    }

    private sealed class Viewpoint
    {
        public readonly List<UniverseOutput> Outputs = [];
        public Camera Camera;
        public WorldPosition Position;
        public bool Moved;
    }
}
