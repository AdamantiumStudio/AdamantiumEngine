using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Engine.Tools;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// Runs its <see cref="ToolsProcessor"/>s once per frame: what sits over the scene first, then the one pointer tool in
/// use. Only an editor or a viewer creates it; a universe without one has no tools. Its universe watches it: changing the
/// tool draws a frame.
/// </summary>
public class ToolsService : EntityService, INotifyUniverse, ITopLayer
{
    private PointerTool tool;
    private volatile PointerTool requested;
    private IUniverseWatcher watcher;

    public ToolsService(EntityWorld world)
        : base(world)
    {
        Priority = 1;
    }

    public override bool IsUpdateService => true;
    public override bool IsRenderingService => false;
    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public Observatory Observatory { get; private set; }

    /// <summary>The scene the tools work in: the one of the output under the pointer, else of the one taking the
    /// keyboard, else the last one worked in - the main scene to begin with. Found at the start of every frame.</summary>
    public Scene Scene { get; private set; }

    /// <summary>What is selected in <see cref="Scene"/>.</summary>
    public Selection Selection => Scene.Selection;

    /// <summary>The tool in use: one at a time, or none. Set from any thread; the change takes effect with the next frame.</summary>
    public PointerTool Tool
    {
        get => requested;
        set
        {
            requested = value;
            UniverseChanged?.Invoke(this, UniverseChangedEventArgs.OneFrame);
        }
    }

    public event EventHandler<UniverseChangedEventArgs> UniverseChanged;

    /// <summary>Raised on the world's thread when a gesture of a tool has changed entities: a handle let go after a drag,
    /// with how each entity stood before the press and after the release.</summary>
    public event EventHandler<EntityEditEventArgs> Edited;

    internal void TellEdited(EntityEdit edit) => Edited?.Invoke(this, new EntityEditEventArgs(edit));

    /// <summary>Whether something over the scene has taken the pointer this frame; the tool then leaves it alone.</summary>
    public bool IsPointerTaken { get; private set; }

    /// <summary>What a click would select where the pointer is now; the tool in use finds it every frame.</summary>
    public Entity Hovered { get; set; }

    public void TakePointer()
    {
        IsPointerTaken = true;
    }

    /// <summary>Whether a tool's drawing on top, or a plate to change, covers <paramref name="pixel"/> of
    /// <paramref name="output"/>; on the world's thread, as the controls read the frame's input.</summary>
    public bool Covers(UniverseOutput output, Vector2F pixel)
    {
        if (Observatory == null || output.Camera is not { } camera)
        {
            return false;
        }

        var processors = Processors;
        for (int i = 0; i < processors.Count; i++)
        {
            if (processors[i].IsEnabled && processors[i] is ToolsProcessor processor && processor.IsOnTopAt(camera, pixel))
            {
                return true;
            }
        }

        // A plate is chosen only to be changed: under a tool that moves, turns or scales; else its controls are pressed.
        return Tool is { Transforms: true } && EntityWorld.Satellites.TryGet(out IControlsPicking plates)
            && plates.TryPickAt(camera, pixel, out _);
    }

    /// <summary>What a click along <paramref name="ray"/> lands on: what the editor shows over the scene - drawn in front
    /// of it, wherever it stands - or else the nearest part of the scene.</summary>
    public PickHit PickEntity(in PickRay ray)
    {
        var shown = PickShown(ray);
        return shown.IsHit ? shown : PickForm(ray);
    }

    /// <summary>What a click along <paramref name="ray"/> selects - or, <paramref name="removing"/>, takes out: what the
    /// editor shows over the scene, as an icon, as it is - drawn in front, it stands for that one entity; else a part of
    /// the scene's form as the selection chooses it (<see cref="Selection.GetClickTarget"/>,
    /// <see cref="Selection.GetDeselectTarget"/>). Null for nothing.</summary>
    public Entity GetClickTarget(in PickRay ray, bool removing = false)
    {
        var shown = PickShown(ray);
        if (shown.IsHit)
        {
            return shown.Entity;
        }

        // A plate stands over the scene, under what the editor shows: it is chosen as it is, its place or its entity.
        if (EntityWorld.Satellites.TryGet(out IControlsPicking plates) && plates.TryPickAt(ray.Camera, ray.Pixel, out var plate))
        {
            return plate;
        }

        var form = PickForm(ray);
        if (!form.IsHit)
        {
            return null;
        }

        return removing ? Selection.GetDeselectTarget(form.Entity) : Selection.GetClickTarget(form.Entity);
    }

    private PickHit PickForm(in PickRay ray) => Picking.PickMeshes(Scene.Index, ray, withDisabled: true);

    private PickHit PickShown(in PickRay ray)
    {
        var nearest = default(PickHit);
        var processors = Processors;
        for (int i = 0; i < processors.Count; i++)
        {
            if (processors[i] is ToolsProcessor processor)
            {
                nearest = PickHit.Nearest(nearest, processor.PickEntity(ray));
            }
        }

        return nearest;
    }

    /// <summary>What <paramref name="frame"/> on <paramref name="camera"/>'s output selects - or,
    /// <paramref name="removing"/>, takes out - as a click on each would: the parts of the scene with a form it takes,
    /// each as <see cref="GetClickTarget"/> gives it, and what the editor shows over the scene as it is; each once,
    /// into <paramref name="into"/>.</summary>
    public void ChooseIn(CameraBase camera, in ScreenFrame frame, List<Entity> into, bool removing = false)
    {
        framedParts.Clear();
        FrameForm(camera, in frame, framedParts);
        foreach (var part in framedParts)
        {
            var target = removing ? Selection.GetDeselectTarget(part) : Selection.GetClickTarget(part);
            // A generated part with nothing lasting over it chooses nothing.
            if (target != null && !into.Contains(target))
            {
                into.Add(target);
            }
        }

        framedParts.Clear();
        FrameShown(camera, in frame, framedParts);
        foreach (var entity in framedParts)
        {
            if (!into.Contains(entity))
            {
                into.Add(entity);
            }
        }
    }

    private readonly List<Entity> framedParts = [];

    /// <summary>What <paramref name="frame"/> on <paramref name="camera"/>'s output takes, as <see cref="PickEntity"/> is
    /// what a click lands on: the parts of the scene with a form - all their points inside the frame, or for a crossing
    /// one any of them or the frame's middle on them - and what the editor shows over the scene, into
    /// <paramref name="into"/>.</summary>
    public void PickEntities(CameraBase camera, in ScreenFrame frame, List<Entity> into)
    {
        FrameForm(camera, in frame, into);
        FrameShown(camera, in frame, into);
    }

    private void FrameForm(CameraBase camera, in ScreenFrame frame, List<Entity> into)
    {
        var viewProjection = camera.ViewMatrix * camera.ProjectionMatrix;
        var middle = PickRay.FromCamera(camera, frame.Center);
        var roots = Scene.RootEntities;
        for (int i = 0; i < roots.Count; i++)
        {
            FrameTree(roots[i], camera, in frame, in viewProjection, in middle, into);
        }
    }

    private void FrameShown(CameraBase camera, in ScreenFrame frame, List<Entity> into)
    {
        var processors = Processors;
        for (int i = 0; i < processors.Count; i++)
        {
            if (processors[i] is ToolsProcessor processor)
            {
                processor.PickEntities(camera, in frame, into);
            }
        }

        if (EntityWorld.Satellites.TryGet(out IControlsPicking plates))
        {
            plates.PickIn(camera, frame.Min, frame.Max, frame.Crossing, into);
        }
    }

    private readonly List<(Vector2F Pixel, bool InFront)> shown = [];

    private void FrameTree(Entity entity, CameraBase camera, in ScreenFrame frame, in Matrix4x4F viewProjection,
        in PickRay middle, List<Entity> into)
    {
        if (!entity.Visible)
        {
            return;
        }

        if (!entity.IgnoreInCollisionDetection && Framed(entity, camera, in frame, in viewProjection, in middle))
        {
            into.Add(entity);
        }

        var children = entity.Dependencies;
        for (int i = 0; i < children.Count; i++)
        {
            FrameTree(children[i], camera, in frame, in viewProjection, in middle, into);
        }
    }

    private bool Framed(Entity entity, CameraBase camera, in ScreenFrame frame, in Matrix4x4F viewProjection,
        in PickRay middle)
    {
        var metadata = entity.Transform.GetMetadata(camera);
        var mesh = entity.GetComponent<MeshData>() is { IsEnabled: true } data ? data.Mesh : null;
        if (!metadata.Enabled || mesh == null || !mesh.HasPoints)
        {
            return false;
        }

        var toClip = metadata.WorldMatrixF * viewProjection;
        var points = mesh.Points;
        var posed = Skin.DrawnOn(entity)?.PosePoints(mesh);
        shown.Clear();
        for (int i = 0; i < points.Length; i++)
        {
            var point = posed != null ? posed[i] : points[i].As<float>();
            var w = point.X * toClip.M14 + point.Y * toClip.M24 + point.Z * toClip.M34 + toClip.M44;
            var pixel = Vector3F.Project(point, 0, 0, camera.Width, camera.Height, 0, 1, toClip);
            var inFront = w > 1e-6f;
            shown.Add((new Vector2F(pixel.X, pixel.Y), inFront));
            var inside = inFront && frame.Contains(shown[i].Pixel);
            if (frame.Crossing && inside)
            {
                return true;
            }

            if (!frame.Crossing && !inside)
            {
                return false;
            }
        }

        if (!frame.Crossing)
        {
            return true;
        }

        var indices = mesh.Indices;
        var count = indices.Length > 0 ? indices.Length : points.Length;
        var topology = mesh.MeshTopology;
        var partlyBehind = false;
        if (topology == PrimitiveType.TriangleList)
        {
            for (int i = 0; i + 2 < count; i += 3)
            {
                var front = Seen(indices, i, out var a) & Seen(indices, i + 1, out var b) & Seen(indices, i + 2, out var c);
                if (front && frame.Touches(a, b, c))
                {
                    return true;
                }

                partlyBehind |= !front;
            }
        }
        else if (topology == PrimitiveType.LineList)
        {
            for (int i = 0; i + 1 < count; i += 2)
            {
                var front = Seen(indices, i, out var a) & Seen(indices, i + 1, out var b);
                if (front && frame.Touches(a, b))
                {
                    return true;
                }

                partlyBehind |= !front;
            }
        }
        else
        {
            partlyBehind = true;
        }

        return partlyBehind && HitThroughFrame(entity, camera, in frame, in middle);
    }

    private static bool HitThroughFrame(Entity entity, CameraBase camera, in ScreenFrame frame, in PickRay middle)
    {
        if (Hits(entity, in middle))
        {
            return true;
        }

        var corners = new[] { frame.Min, frame.Max, new Vector2F(frame.Min.X, frame.Max.Y), new Vector2F(frame.Max.X, frame.Min.Y) };
        foreach (var corner in corners)
        {
            if (Hits(entity, PickRay.FromCamera(camera, corner)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Hits(Entity entity, in PickRay ray) =>
        entity.Pick(ray, PickMode.Triangles, withDisabled: true) is { IsHit: true } hit && hit.Entity == entity;

    private bool Seen(int[] indices, int at, out Vector2F pixel)
    {
        var index = indices.Length > 0 ? indices[at] : at;
        var point = index >= 0 && index < shown.Count ? shown[index] : default;
        pixel = point.Pixel;
        return point.InFront;
    }

    public override void Initialize()
    {
        Observatory = EntityWorld.Satellites.Get<Observatory>();
        Scene = EntityWorld.MainScene;
        if (EntityWorld.Satellites.TryGet(out watcher))
        {
            watcher.Watch(this);
        }
    }

    private Scene WorkedIn()
    {
        var scene = Observatory?.PointerScene ?? Observatory?.KeyboardScene ?? Scene;
        return scene is { IsRemoved: false } ? scene : EntityWorld.MainScene;
    }

    public override void UnloadContent()
    {
        watcher?.ReleaseWatch(this);
        watcher = null;
        base.UnloadContent();
    }

    public override void Update(AppTime appTime)
    {
        var next = requested;
        if (next != tool)
        {
            DetachProcessor(tool);
            tool = next;
            AttachProcessor(tool);
            // The tool works from this frame on, and at a breakpoint no other comes.
            SyncProcessors();
        }

        // What is shown over the scene - its controls - may have taken the pointer of the output under it first.
        IsPointerTaken = Observatory?.PointerInput is { IsPointerTaken: true };
        Hovered = null;
        Scene = WorkedIn();
        base.Update(appTime);

        var cameras = Observatory?.CurrentCameras ?? [];
        for (int i = 0; i < cameras.Count; i++)
        {
            cameras[i].Reorbit();
        }
    }
}
