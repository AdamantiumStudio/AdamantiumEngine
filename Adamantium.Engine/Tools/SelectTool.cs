using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;

namespace Adamantium.Engine.Tools;

/// <summary>
/// Selects what a click lands on, as <see cref="ToolsService.GetClickTarget"/> gives it - a model whole first, its parts
/// once something of it is selected, an icon's entity as it is - with Shift held adding it to the selection, with Control
/// taking it out; a marked entity or a spawn point shown by its icon (<see cref="EntityIcons.IsMarked"/>,
/// <see cref="EntityIcons.IconOf"/>) - clicked by the icon or its own form - is also dragged in the plane facing the eye,
/// one with meshes of its own and no icon is not. A drag from nothing, or from an entity the press does not drag - its
/// click waits for the release - draws a frame across the screen that selects, CAD style, what lies wholly inside it
/// when drawn to the right and whatever it touches when drawn to the left (<see cref="ScreenFrame"/>), each as a click
/// on it would choose it (<see cref="ToolsService.ChooseIn"/>); a click on nothing selects nothing.
/// </summary>
public class SelectTool : PointerTool
{
    private const float FrameSlop = 4;
    private const float Depth = 1;
    private const float Dash = 6;
    private const float Gap = 4;
    private static readonly Vector4F WindowColor = new(0.3f, 0.55f, 1f, 1f);
    private static readonly Vector4F CrossingColor = new(0.35f, 0.85f, 0.45f, 1f);
    private const float FillStrength = 0.15f;

    private readonly MoveHandles mover = new();
    private readonly List<Entity> framed = [];
    private readonly Entity frame = new(null, "Frame");
    private readonly Entity fill;
    private readonly Entity border;
    private readonly Mesh borderMesh = new(PrimitiveType.LineList);
    private readonly List<Vector3<double>> borderPoints = [];
    private readonly List<int> borderIndices = [];
    private bool pressed;
    private bool framing;
    private Entity pressedOn;
    private Camera frameCamera;
    private Vector2F frameFrom;
    private Vector2F frameTo;

    public SelectTool()
    {
        fill = Part("Fill", UnitSquare());
        border = Part("Border", borderMesh);
    }

    // Only what its icon shows: a marked entity with a look of its own - a terrain, a water - is moved by the move tool.
    protected override Handles DragsClicked(Entity entity) =>
        EntityIcons.IsMarked(entity) && Find<EntityIcons>()?.IconOf(entity) != null ? mover : null;

    /// <summary>Whether a press on an entity it would drag waits for the release to click it too, and draws a frame
    /// instead once the pointer moves away: for a tool whose click cannot be taken back.</summary>
    protected virtual bool ClicksOnRelease => false;

    protected override bool PressedOnNothing(InputWormhole input, Camera camera) => BeginGesture(input, camera, null);

    protected override bool PressedOn(Entity entity, InputWormhole input, Camera camera) =>
        (ClicksOnRelease || DragsClicked(entity) == null) && BeginGesture(input, camera, entity);

    private bool BeginGesture(InputWormhole input, Camera camera, Entity entity)
    {
        pressed = true;
        framing = false;
        pressedOn = entity;
        frameCamera = camera;
        frameFrom = input.RelativePosition;
        frameTo = frameFrom;
        return true;
    }

    protected override bool ContinueGesture(InputWormhole input, Camera camera)
    {
        if (!pressed)
        {
            return false;
        }

        if (camera != frameCamera)
        {
            pressed = false;
            framing = false;
            pressedOn = null;
            return false;
        }

        if (input.IsMouseButtonDown(MouseButton.Left))
        {
            // Only while held: read once a frame, the pointer has moved on by the frame the button is seen let go in.
            frameTo = input.RelativePosition;
            framing |= Vector2F.Distance(frameTo, frameFrom) > FrameSlop * camera.PixelsPerPoint;
            Tools.TakePointer();
            return true;
        }

        EndGesture();
        return true;
    }

    protected override void EndGesture()
    {
        if (!pressed)
        {
            return;
        }

        pressed = false;
        if (!framing)
        {
            if (pressedOn != null)
            {
                // Gone from the scene since the press - deleted with a key - it is no click.
                if (pressedOn.Scene == Tools.Scene)
                {
                    Clicked(pressedOn);
                }
            }
            else if (!Modifier(Keys.Shift) && !Modifier(Keys.Control))
            {
                Clicked(null);
            }

            pressedOn = null;
            return;
        }

        pressedOn = null;
        framing = false;
        framed.Clear();
        Tools.ChooseIn(frameCamera, new ScreenFrame(frameFrom, frameTo), framed, removing: Modifier(Keys.Control));
        Framed(framed);
    }

    /// <summary>What a frame drawn across the screen took: selects it - with Shift adding it to the selection, with
    /// Control taking it out.</summary>
    protected virtual void Framed(IReadOnlyList<Entity> entities)
    {
        if (Modifier(Keys.Shift))
        {
            Tools.Selection.Add(entities);
        }
        else if (Modifier(Keys.Control))
        {
            Tools.Selection.Remove(entities);
        }
        else
        {
            Tools.Selection.Select(entities);
        }
    }

    // The frame being dragged over everything, the scene's controls too: the gesture in hand stays whole.
    public override void DrawOnTop(ToolsOverlayProcessor overlay)
    {
        base.DrawOnTop(overlay);
        if (!framing || overlay.Camera != frameCamera)
        {
            return;
        }

        var shown = new ScreenFrame(frameFrom, frameTo);
        var color = shown.Crossing ? CrossingColor : WindowColor;
        var size = shown.Max - shown.Min;
        Show(fill, Matrix4x4.CreateScale<float>(size.X, size.Y, 1) * Matrix4x4.CreateTranslation<float>(shown.Min.X, shown.Min.Y, Depth), color,
            FillStrength);
        Outline(shown);
        Show(border, Matrix4x4.CreateTranslation<float>(0, 0, Depth), color, 1);
        overlay.DrawOnScreen(frame);
    }

    protected override void OnDetached()
    {
        pressed = false;
        framing = false;
        pressedOn = null;
        base.OnDetached();
    }

    private void Show(Entity part, Matrix4x4F world, Vector4F color, float strength)
    {
        var metadata = part.Transform.GetMetadata(frameCamera);
        metadata.WorldMatrixF = world;
        metadata.Enabled = true;
        var material = part.GetComponent<Material>();
        material.MeshColor = new Vector3F(color.X, color.Y, color.Z);
        material.Transparency = color.W * strength;
    }

    private void Outline(in ScreenFrame shown)
    {
        borderPoints.Clear();
        borderIndices.Clear();
        var a = shown.Min;
        var b = new Vector2F(shown.Max.X, shown.Min.Y);
        var c = shown.Max;
        var d = new Vector2F(shown.Min.X, shown.Max.Y);
        Edge(a, b, shown.Crossing);
        Edge(b, c, shown.Crossing);
        Edge(c, d, shown.Crossing);
        Edge(d, a, shown.Crossing);
        borderMesh.SetPoints(borderPoints);
        borderMesh.SetIndices(borderIndices);
    }

    private void Edge(Vector2F from, Vector2F to, bool dashed)
    {
        var length = Vector2F.Distance(from, to);
        var step = dashed ? Dash + Gap : length;
        for (var at = 0f; at < length; at += step)
        {
            var end = dashed ? Math.Min(at + Dash, length) : length;
            var start = from + (to - from) * (length > 0 ? at / length : 0);
            var stop = from + (to - from) * (length > 0 ? end / length : 0);
            borderIndices.Add(borderPoints.Count);
            borderPoints.Add(new Vector3<double>(start.X, start.Y, 0));
            borderIndices.Add(borderPoints.Count);
            borderPoints.Add(new Vector3<double>(stop.X, stop.Y, 0));
            if (!dashed)
            {
                break;
            }
        }
    }

    private Entity Part(string name, Mesh mesh)
    {
        var part = new Entity(frame, name);
        part.AddComponent(new MeshData { Mesh = mesh });
        part.AddComponent(new Material { HighlightColor = Vector4F.One, Transparency = 1 });
        return part;
    }

    private static Mesh UnitSquare()
    {
        var mesh = new Mesh(PrimitiveType.TriangleList);
        mesh.SetPoints(new List<Vector3<double>> { new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0) });
        mesh.SetIndices(new List<int> { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 });
        return mesh;
    }
}
