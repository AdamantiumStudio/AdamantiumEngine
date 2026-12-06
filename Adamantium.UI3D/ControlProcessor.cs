using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>Shows the scene's <see cref="IUIComponent3D"/> trees over their entities, after the scene and before the
/// editor's tools, knowing none of their controls by its kind: each root - a component of its entity - is measured,
/// stood against its entity's point by its alignment - over it by the middle of its bottom edge unless it says
/// otherwise - turned to the camera, as big on the screen however far it is, and asked to draw its tree, at its
/// entity's depth, so what the scene drew in front of it hides it.</summary>
public sealed partial class ControlProcessor : RenderingProcessor
{
    // A root as this frame shows it.
    private readonly record struct Shown(IUIComponent3D Root, Vector3F Pixel);

    private static readonly SizeF Unbounded = new(float.PositiveInfinity, float.PositiveInfinity);

    private readonly List<Shown> _shown = [];
    // The roots shown this frame and the last: those the last had and this one has not let go of their resources.
    private HashSet<IUIComponent3D> _measured = [];
    private HashSet<IUIComponent3D> _measuredBefore = [];
    // Pixels a point: the controls' sizes are in points.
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
            RenderAll();
        }

        ReleaseUnmeasured();
    }

    // The scene draws its own output; this one adds to it.
    public override void EndDraw()
    {
    }

    // The roots shown last frame and not this one let go of what their trees keep to be drawn.
    private void ReleaseUnmeasured()
    {
        foreach (var root in _measuredBefore)
        {
            if (!_measured.Contains(root))
            {
                root.Release();
            }
        }

        (_measuredBefore, _measured) = (_measured, _measuredBefore);
        _measured.Clear();
    }

    private static void ReleaseAll(HashSet<IUIComponent3D> roots)
    {
        foreach (var root in roots)
        {
            root.Release();
        }

        roots.Clear();
    }

    // Each enabled root of a shown entity the camera sees, measured and placed over its entity's point.
    private void Collect(Scene scene)
    {
        _shown.Clear();
        var camera = ActiveCamera;
        var forward = camera.Forward.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var root in scene.Components.Of<IUIComponent3D>())
        {
            var owner = root.Owner;
            if (!root.IsEnabled || owner == null || !IsShown(owner))
            {
                continue;
            }

            var inRender = owner.Transform.WorldPosition.OffsetFrom(camera.WorldPosition) + root.Offset;
            if (!ScreenPlacement.TryProject(inRender, forward, viewProjection, camera.Width, camera.Height,
                    root.FarthestDistance, out var pixel))
            {
                continue;
            }

            root.Measure(Unbounded, this);
            root.Arrange(ScreenPlacement.Against(new Vector2F(pixel.X, pixel.Y), root.DesiredSize, root.HorizontalAlignment,
                root.VerticalAlignment));
            _measured.Add(root);
            _shown.Add(new Shown(root, pixel));
        }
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
}
