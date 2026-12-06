using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>Shows the scene's <see cref="UIComponent3D"/>s over their entities, after the scene and before the editor's
/// tools, knowing none of them by its kind: each entity's enabled controls are measured, stood one above another over its
/// point - turned to the camera, as big on the screen however far they are - placed, and asked to draw themselves, at
/// their entity's depth, so what the scene drew in front of them hides them.</summary>
public sealed partial class ControlProcessor : RenderingProcessor
{
    // The controls of one entity, as this frame shows them.
    private struct Shown
    {
        public Vector3F Pixel;
        public int First;
        public int Count;
        public bool ShowsThroughWalls;
    }

    private static readonly SizeF Unbounded = new(float.PositiveInfinity, float.PositiveInfinity);

    private readonly List<Shown> _shown = [];
    private readonly List<UIComponent3D> _controls = [];
    private readonly List<SizeF> _sizes = [];
    private readonly List<RectangleF> _placed = [];
    private readonly HashSet<Entity> _owners = [];
    // The controls measured this frame and the last: those the last had and this one has not let go of their resources.
    private HashSet<UIComponent3D> _measured = [];
    private HashSet<UIComponent3D> _measuredBefore = [];
    // Pixels a point: the styles' sizes are in points.
    private float _scale = 1;

    /// <summary>After the scene (0) and before the editor's tools (100).</summary>
    public override int Order => 50;

    protected override void CreateDeviceResources()
    {
        DisposeDeviceResources();
        _sprites = new SpriteBatch(GraphicsDevice);
        _fonts = new FontRenderer(GraphicsDevice);
        base.CreateDeviceResources();
    }

    protected override void OnDetached()
    {
        DisposeDeviceResources();
        ReleaseAll(_measured);
        ReleaseAll(_measuredBefore);
        base.OnDetached();
    }

    public override void Draw(AppTime appTime)
    {
        ActiveCamera = Window.Camera;
        var scene = Scene;
        if (ActiveCamera == null || scene == null)
        {
            return;
        }

        FontAtlasStore.PumpReadyGlyphs();
        _scale = ActiveCamera.PixelsPerPoint;
        Collect(scene);
        if (_shown.Count > 0)
        {
            // The farthest first, so a nearer half-transparent background blends over it: the depth is reversed.
            _shown.Sort(static (one, other) => one.Pixel.Z.CompareTo(other.Pixel.Z));
            Arrange();
            RenderAll();
        }

        ReleaseUnmeasured();
    }

    // The controls shown last frame and not this one let go of what they keep to be drawn.
    private void ReleaseUnmeasured()
    {
        foreach (var control in _measuredBefore)
        {
            if (!_measured.Contains(control))
            {
                control.Release();
            }
        }

        (_measuredBefore, _measured) = (_measured, _measuredBefore);
        _measured.Clear();
    }

    private static void ReleaseAll(HashSet<UIComponent3D> controls)
    {
        foreach (var control in controls)
        {
            control.Release();
        }

        controls.Clear();
    }

    // The scene draws its own output; this one adds to it.
    public override void EndDraw()
    {
    }

    // Each shown entity with enabled controls the camera sees, its controls in the order the entity has them, measured.
    private void Collect(Scene scene)
    {
        _shown.Clear();
        _controls.Clear();
        _sizes.Clear();
        _owners.Clear();
        var camera = ActiveCamera;
        var forward = camera.Forward.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var control in scene.Components.Of<UIComponent3D>())
        {
            var owner = control.Owner;
            if (!control.IsEnabled || owner == null || !_owners.Add(owner) || !IsShown(owner))
            {
                continue;
            }

            var components = owner.Components;
            var lead = LeadOf(components);
            var inRender = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + lead.Offset;
            if (!ScreenPlacement.TryProject(inRender, forward, viewProjection, camera.Width, camera.Height,
                    lead.FarthestDistance, out var pixel))
            {
                continue;
            }

            var first = _controls.Count;
            for (var index = 0; index < components.Count; index++)
            {
                if (components[index] is UIComponent3D { IsEnabled: true } ofOwner)
                {
                    ofOwner.Measure(Unbounded, this);
                    _measured.Add(ofOwner);
                    _controls.Add(ofOwner);
                    _sizes.Add(ofOwner.DesiredSize);
                }
            }

            _shown.Add(new Shown
            {
                Pixel = pixel,
                First = first,
                Count = _controls.Count - first,
                ShowsThroughWalls = lead.ShowsThroughWalls,
            });
        }
    }

    // The entity's first enabled control, which places its controls.
    private static UIComponent3D LeadOf(IReadOnlyList<IComponent> components)
    {
        for (var index = 0; index < components.Count; index++)
        {
            if (components[index] is UIComponent3D { IsEnabled: true } control)
            {
                return control;
            }
        }

        return null;
    }

    // Whether the entity and every entity above it is visible, as the scene draws only those.
    private static bool IsShown(Entity entity)
    {
        for (var at = entity; at != null; at = at.Owner)
        {
            if (!at.Visible)
            {
                return false;
            }
        }

        return true;
    }

    // Each entity's controls stood one above another over its point and placed there.
    private void Arrange()
    {
        _placed.Clear();
        CollectionsMarshal.SetCount(_placed, _controls.Count);
        var placed = CollectionsMarshal.AsSpan(_placed);
        var sizes = CollectionsMarshal.AsSpan(_sizes);
        foreach (var shown in _shown)
        {
            var gap = MathF.Round(_controls[shown.First].ShownStyle.Gap * _scale);
            ScreenPlacement.Stack(new Vector2F(shown.Pixel.X, shown.Pixel.Y), sizes.Slice(shown.First, shown.Count),
                gap, placed.Slice(shown.First, shown.Count));
            for (var index = shown.First; index < shown.First + shown.Count; index++)
            {
                _controls[index].Arrange(placed[index]);
            }
        }
    }
}
