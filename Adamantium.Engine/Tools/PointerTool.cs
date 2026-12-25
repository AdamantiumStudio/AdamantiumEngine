using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Engine.EntityServices;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;

namespace Adamantium.Engine.Tools;

/// <summary>
/// A tool: a modifier or creator driven by the mouse, one in use at a time. A drag goes to the nearest of its handles; a
/// click anywhere else selects what is under the pointer. A selected light brings its own handles to whichever tool is in
/// use, so a light is moved and sized without switching tools; a selected body shows its center of mass in every tool,
/// dragged where the tool has no handles of its own in the way. A drag is measured from where the eye stood when it began,
/// so a camera riding on what is dragged does not carry the pointer, and the target after it, further every frame; it
/// stops when the selection or the output's camera changes under it.
/// </summary>
public abstract class PointerTool : ToolsProcessor
{
    private readonly Handles[] own;
    private readonly Handles[] lightHandles = [new PointLightHandles(), new SpotLightHandles()];
    private readonly CenterOfMassHandles centerHandles = new();
    private readonly List<Handles> active = [];
    private const float ClickSlop = 4;
    private Handles dragged;
    private Entity dragTarget;
    private Camera dragCamera;
    private WorldPosition dragEye;
    private bool dragBegun;
    private Entity pressedHandle;
    private PickRay pressRay;
    private Vector2F pressedAt;
    private readonly Entity group = new(null, "Selection");
    private readonly List<Held> held = [];
    private IReadOnlyList<Entity> groupItems;
    private WorldPosition groupStart;
    private bool groupTurned;
    private Scene targetScene;
    private readonly List<Entity> _edited = [];
    private readonly List<EditedState> _editedBefore = [];

    protected PointerTool(params Handles[] own)
    {
        this.own = own;
    }

    public override int Order => 100;

    /// <summary>How close to a line of a handle the pointer has to be to take it, in points: pixels at 100% scale.</summary>
    public float PickAperture { get; set; } = 6;

    /// <summary>Whether the tool's handles work several selected entities at once, about their common center: a hidden
    /// stand-in at the center takes the handles, and each entity follows what is done to it.</summary>
    protected virtual bool WorksGroups => false;

    /// <summary>Whether a selected light and a selected body's center of mass bring their own handles to the tool; a
    /// tool that changes nothing by dragging leaves them out.</summary>
    protected virtual bool ShowsLightHandles => true;

    /// <summary>Whether it moves, turns or scales what it chooses: a plate under the pointer is then chosen to change, not
    /// pressed.</summary>
    public virtual bool Transforms => false;

    /// <summary>Along which axes its handles stand; set on the world's thread, it shows from the next frame.</summary>
    public HandleAxes HandleAxes { get; set; }

    public override void Update(AppTime appTime)
    {
        targetScene = Tools.Scene;
        var target = TargetOf(Tools.Selection);
        CollectActive(target);

        var cameras = Tools.Observatory.CurrentCameras;
        for (int i = 0; i < active.Count; i++)
        {
            for (int j = 0; j < cameras.Count; j++)
            {
                active[i].Place(target, cameras[j]);
            }
        }

        if (Tools.Observatory.PointerOutput is not { Camera: { } camera, Input: { CanLocatePointer: true } input })
        {
            // Held, the pointer stays over its output: gone, it was let go - in the frame it left in, too.
            if (dragged != null)
            {
                dragged = null;
                EndEdit();
            }

            EndGesture();
            Highlight(null, null);
            return;
        }

        var ray = PickRay.FromCamera(camera, input.RelativePosition);

        if (ContinueGesture(input, camera))
        {
            Highlight(null, null);
            return;
        }

        if (dragged != null)
        {
            if (input.IsMouseButtonDown(MouseButton.Left) && target == dragTarget && camera == dragCamera
                && (target != group || ReferenceEquals(Tools.Selection.Items, groupItems))
                && (active.Contains(dragged) || dragged == DragsClicked(target)))
            {
                var fromEye = dragEye.OffsetFrom(camera.WorldPosition);
                if (!dragBegun)
                {
                    // A press on the entity is a click until the pointer moves away from where it went down; one on a
                    // handle, until it moves at all: what turns or goes by itself goes on till then.
                    var slop = pressedHandle == null ? ClickSlop * camera.PixelsPerPoint : 0;
                    if (Vector2F.Distance(input.RelativePosition, pressedAt) <= slop)
                    {
                        return;
                    }

                    if (target == group)
                    {
                        HoldGroup();
                    }

                    BeginEdit(target);
                    dragged.BeginDrag(target, pressedHandle, pressRay.Moved(fromEye));
                    dragBegun = true;
                }

                var stood = target.Transform.Rotation;
                dragged.Drag(target, ray.Moved(fromEye));
                if (target == group)
                {
                    FollowGroup();
                }
                else if (target.Transform.Rotation != stood)
                {
                    EntityPlacements.FollowTurn(target);
                }

                return;
            }

            dragged = null;
            EndEdit();
        }

        if (Tools.IsPointerTaken || input.IsMouseButtonDown(MouseButton.Right))
        {
            Highlight(null, null);
            return;
        }

        var hit = PickHandles(ray, PickAperture * camera.PixelsPerPoint, out var owner);
        Highlight(owner, hit.Entity);
        var under = hit.IsHit ? null : Tools.GetClickTarget(ray, removing: Modifier(Keys.Control));
        Tools.Hovered = under;

        if (!input.IsMouseButtonPressed(MouseButton.Left))
        {
            return;
        }

        if (hit.IsHit)
        {
            Press(owner, hit.Entity, target, camera, ray, input.RelativePosition);
            groupItems = Tools.Selection.Items;
            return;
        }

        if (under == null ? PressedOnNothing(input, camera) : PressedOn(under, input, camera))
        {
            return;
        }

        Clicked(under);
        if (!Modifier(Keys.Shift) && !Modifier(Keys.Control) && DragsClicked(under) is { } mover)
        {
            Press(mover, null, under, camera, ray, input.RelativePosition);
        }
    }

    private void Press(Handles handles, Entity handle, Entity target, Camera camera, in PickRay ray, Vector2F at)
    {
        dragged = handles;
        pressedHandle = handle;
        dragTarget = target;
        dragCamera = camera;
        dragEye = camera.WorldPosition;
        dragBegun = false;
        pressRay = ray;
        pressedAt = at;
    }

    /// <summary>A click on <paramref name="entity"/>, or on nothing for null: selects it - with Shift adding it to the
    /// selection, with Control taking it out.</summary>
    protected virtual void Clicked(Entity entity)
    {
        if (Modifier(Keys.Shift))
        {
            Tools.Selection.Add([entity]);
        }
        else if (Modifier(Keys.Control))
        {
            Tools.Selection.Remove([entity]);
        }
        else
        {
            Tools.Selection.Current = entity;
        }
    }

    private Entity TargetOf(Selection selection)
    {
        var items = selection.Items;
        if (!WorksGroups || items.Count < 2)
        {
            return LookedThrough(selection.Current) ? null : selection.Current;
        }

        if (dragged == null || dragTarget != group)
        {
            // The mean of the pivots, as the first one plus the mean way from it: points add only as ways between them.
            var first = Handles.PivotOf(items[0]);
            var fromFirst = Vector3<double>.Zero;
            for (int i = 1; i < items.Count; i++)
            {
                fromFirst += Handles.PivotOf(items[i]) - first;
            }

            group.Transform.Position = first + fromFirst / items.Count;
            group.Transform.Rotation = Quaternion<double>.Identity;
            group.Transform.ScaleFactor = Vector3F.One;
        }

        return group;
    }

    private bool LookedThrough(Entity entity)
    {
        if (entity == null)
        {
            return false;
        }

        var cameras = Tools.Observatory.CurrentCameras;
        for (int i = 0; i < cameras.Count; i++)
        {
            if (cameras[i].Owner == entity)
            {
                return true;
            }
        }

        return false;
    }

    private void HoldGroup()
    {
        groupItems = Tools.Selection.Items;
        groupStart = group.Transform.Position;
        groupTurned = false;
        held.Clear();
        for (int i = 0; i < groupItems.Count; i++)
        {
            var entity = groupItems[i];
            if (!UnderSelected(entity))
            {
                var transform = entity.Transform;
                held.Add(new Held(entity, Handles.PivotOf(entity), transform.Position, transform.Rotation, transform.ScaleFactor,
                    Matrix4x4.CreateFromQuaternion<float>(Handles.WorldRotationOf(entity, transform.Rotation.As<float>()))));
            }
        }
    }

    private void FollowGroup()
    {
        var transform = group.Transform;
        var turn = transform.Rotation;
        var scale = transform.ScaleFactor;
        var moved = transform.Position - groupStart;
        var turns = turn.Angle > 1e-6;
        // Only moved, an entity keeps its own turn, which something else may be turning on - a planet's spin.
        groupTurned |= turns;
        for (int i = 0; i < held.Count; i++)
        {
            var item = held[i];
            var fromCenter = (item.Pivot - groupStart) * scale.As<double>();
            var pivot = groupStart + Vector3.Transform(fromCenter, turn) + moved;
            var entity = item.Entity;
            entity.Transform.Position = item.Position + Handles.ParentVector(entity, pivot - item.Pivot);
            if (groupTurned)
            {
                entity.Transform.Rotation = turns
                    ? Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(
                        Vector3<double>.Normalize(Handles.ParentVector(entity, turn.Axis)), turn.Angle),
                        item.Rotation)
                    : item.Rotation;
                EntityPlacements.FollowTurn(entity);
            }

            entity.Transform.ScaleFactor = item.Scale * AlongOwnAxes(item.Axes, scale);
        }
    }

    private bool UnderSelected(Entity entity)
    {
        for (var owner = entity.Owner; owner != null; owner = owner.Owner)
        {
            if (Tools.Selection.Contains(owner))
            {
                return true;
            }
        }

        return false;
    }

    private readonly record struct Held(Entity Entity, WorldPosition Pivot, WorldPosition Position, Quaternion<double> Rotation, Vector3F Scale,
        Matrix4x4F Axes);

    private static Vector3F AlongOwnAxes(in Matrix4x4F axes, Vector3F worldScale) => new(
        (new Vector3F(axes.M11, axes.M12, axes.M13) * worldScale).Length(),
        (new Vector3F(axes.M21, axes.M22, axes.M23) * worldScale).Length(),
        (new Vector3F(axes.M31, axes.M32, axes.M33) * worldScale).Length());

    /// <summary>The handles that drag an entity by a press on the entity itself, with no handle taken, once the pointer
    /// moves; null when a press only selects it.</summary>
    protected virtual Handles DragsClicked(Entity entity) => null;

    /// <summary>A press of the left button on nothing - no handle, no entity: true when the tool takes it as the start of
    /// a gesture of its own, which <see cref="ContinueGesture"/> then carries on; false lets the press clear the
    /// selection.</summary>
    protected virtual bool PressedOnNothing(InputWormhole input, Camera camera) => false;

    /// <summary>A press of the left button on <paramref name="entity"/>, no handle taken: true when the tool takes it as
    /// the start of a gesture of its own, which <see cref="ContinueGesture"/> then carries on; false clicks it at
    /// once.</summary>
    protected virtual bool PressedOn(Entity entity, InputWormhole input, Camera camera) => false;

    /// <summary>Carries on a gesture of the tool's own each frame, before anything else the pointer does; true while it
    /// lasts.</summary>
    protected virtual bool ContinueGesture(InputWormhole input, Camera camera) => false;

    /// <summary>Ends a gesture of the tool's own where it last was: the pointer is over no output any more.</summary>
    protected virtual void EndGesture()
    {
    }

    /// <summary>Whether the key is held on the output taking the keyboard: Shift adds a click's entity to the selection,
    /// Control takes it out.</summary>
    protected bool Modifier(Keys key) => Tools.Observatory.IsKeyHeld(key);

    // The handles stand on what is selected in the scene worked in: only its outputs show them, over the scene's
    // controls too, so a plate never hides the handle that moves it.
    public override void DrawOnTop(ToolsOverlayProcessor overlay)
    {
        if (overlay.Scene != targetScene)
        {
            return;
        }

        for (int i = 0; i < active.Count; i++)
        {
            active[i].Draw(overlay);
        }
    }

    // As Update finds them under the pointer: a handle drawn over a plate takes the press, not the plate's controls.
    public override bool IsOnTopAt(Camera camera, Vector2F pixel)
    {
        return camera.Owner?.Scene == targetScene
               && PickHandles(PickRay.FromCamera(camera, pixel), PickAperture * camera.PixelsPerPoint, out _).IsHit;
    }

    protected override void OnDetached()
    {
        Highlight(null, null);
        dragged = null;
        EndEdit();
        active.Clear();
    }

    private void BeginEdit(Entity target)
    {
        _edited.Clear();
        _editedBefore.Clear();
        if (target == group)
        {
            for (int i = 0; i < held.Count; i++)
            {
                _edited.Add(held[i].Entity);
            }
        }
        else if (target != null)
        {
            _edited.Add(target);
        }

        for (int i = 0; i < _edited.Count; i++)
        {
            _editedBefore.Add(EditedState.Of(_edited[i]));
        }
    }

    private void EndEdit()
    {
        if (_edited.Count == 0)
        {
            return;
        }

        List<EditedEntity> changed = [];
        for (int i = 0; i < _edited.Count; i++)
        {
            var after = EditedState.Of(_edited[i]);
            if (after != _editedBefore[i])
            {
                changed.Add(new EditedEntity(_edited[i], _editedBefore[i], after));
            }
        }

        _edited.Clear();
        _editedBefore.Clear();
        if (changed.Count > 0)
        {
            Tools.TellEdited(new EntityEdit(changed));
        }
    }

    private void CollectActive(Entity target)
    {
        active.Clear();
        AddApplying(own, target);
        if (ShowsLightHandles)
        {
            AddApplying(lightHandles, target);
            // Under the tool's own handles, which stand at nearly the same place, it is only shown.
            centerHandles.CanDrag = active.Count == 0;
            if (centerHandles.AppliesTo(target))
            {
                active.Insert(0, centerHandles);
            }
        }
    }

    private void AddApplying(Handles[] handles, Entity target)
    {
        for (int i = 0; i < handles.Length; i++)
        {
            if (handles[i].AppliesTo(target))
            {
                handles[i].Axes = HandleAxes;
                active.Add(handles[i]);
            }
        }
    }

    private PickHit PickHandles(in PickRay ray, float aperture, out Handles owner)
    {
        owner = null;
        var nearest = default(PickHit);
        for (int i = 0; i < active.Count; i++)
        {
            var hit = active[i].Pick(ray, aperture);
            if (hit.IsHit && (!nearest.IsHit || hit.Depth < nearest.Depth))
            {
                nearest = hit;
                owner = active[i];
            }
        }

        return nearest;
    }

    private void Highlight(Handles owner, Entity handle)
    {
        for (int i = 0; i < active.Count; i++)
        {
            active[i].Highlight(active[i] == owner ? handle : null);
        }
    }
}
