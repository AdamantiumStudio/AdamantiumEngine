using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.UI3D;

/// <summary>Draws the scene's <see cref="Control"/>s over their entities, after the scene and before the editor's tools:
/// each entity's controls one above another over its point, turned to the camera, as big on the screen however far
/// they are, hidden by what the scene drew in front of them. The backgrounds, bars and icons of all of them go in one
/// batch that writes their depth, so a nearer entity's covers a farther one's; their text in one more, tested against
/// it.</summary>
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

    private readonly List<Shown> _shown = [];
    private readonly List<Control> _controls = [];
    private readonly List<SizeF> _sizes = [];
    private readonly List<RectangleF> _placed = [];
    private readonly HashSet<Entity> _owners = [];
    // Pixels a point: the style's sizes are in points.
    private float _scale = 1;
    private SpriteBatch _sprites;
    private FontRenderer _fonts;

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
        ForgetTexts();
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
            Place();
            DrawAll();
        }

        ForgetUnshownTexts();
    }

    // The scene draws its own output; this one adds to it.
    public override void EndDraw()
    {
    }

    // Each shown entity with enabled controls the camera sees, its controls in the order the entity has them, sized.
    private void Collect(Scene scene)
    {
        _shown.Clear();
        _controls.Clear();
        _sizes.Clear();
        _owners.Clear();
        var camera = ActiveCamera;
        var forward = camera.Forward.As<float>();
        var viewProjection = camera.ViewProjectionMatrix;
        foreach (var control in scene.Components.Of<Control>())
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
                if (components[index] is Control { IsEnabled: true } ofOwner)
                {
                    _controls.Add(ofOwner);
                    _sizes.Add(Measure(ofOwner));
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
    private static Control LeadOf(IReadOnlyList<Adamantium.ECS.Components.IComponent> components)
    {
        for (var index = 0; index < components.Count; index++)
        {
            if (components[index] is Control { IsEnabled: true } control)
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

    private SizeF Measure(Control control)
    {
        var style = control.ShownStyle;
        switch (control)
        {
            case TextBlock text:
                return Padded(TextOf(text, text.Text, style), style);
            case Badge badge:
                var badgeSize = Padded(TextOf(badge, CountText(badge), style), style);
                return badgeSize.Width < badgeSize.Height ? new SizeF(badgeSize.Height, badgeSize.Height) : badgeSize;
            case ProgressBar:
                return new SizeF(MathF.Round(style.BarWidth * _scale), MathF.Round(style.BarHeight * _scale));
            case IconPresenter:
                var icon = MathF.Round(style.IconSize * _scale);
                return new SizeF(icon, icon);
            default:
                return default;
        }
    }

    private SizeF Padded(SizeF text, Style style) => text.Width == 0
        ? default
        : new SizeF(text.Width + PaddingOf(style) * 2, text.Height + PaddingOf(style) * 2);

    private float PaddingOf(Style style) => MathF.Round(style.Padding * _scale);

    // Where each shown control stands on the screen, in _placed beside _controls.
    private void Place()
    {
        _placed.Clear();
        CollectionsMarshal.SetCount(_placed, _controls.Count);
        var placed = CollectionsMarshal.AsSpan(_placed);
        var sizes = CollectionsMarshal.AsSpan(_sizes);
        foreach (var shown in _shown)
        {
            var lead = _controls[shown.First];
            ScreenPlacement.Stack(new Vector2F(shown.Pixel.X, shown.Pixel.Y), sizes.Slice(shown.First, shown.Count),
                MathF.Round(lead.ShownStyle.Gap * _scale), placed.Slice(shown.First, shown.Count));
        }
    }

    private void DrawAll()
    {
        var device = GraphicsDevice;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        var depthCompare = device.DepthCompareFunction;
        var blend = device.ColorBlendEnabled;
        var blendEquation = device.ColorBlendEquation;
        try
        {
            // Those hidden behind walls, then those seen through them over everything.
            DrawShapes(throughWalls: false);
            DrawShapes(throughWalls: true);
            DrawTexts();
        }
        finally
        {
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
            device.DepthCompareFunction = depthCompare;
            device.ColorBlendEnabled = blend;
            device.ColorBlendEquation = blendEquation;
        }
    }

    // The backgrounds, bars and icons of the entities hidden behind walls or of those seen through them, in one batch,
    // each at its entity's depth.
    private void DrawShapes(bool throughWalls)
    {
        _sprites.Begin(new Vector2<double>(ActiveCamera.Width, ActiveCamera.Height));
        foreach (var shown in _shown)
        {
            if (shown.ShowsThroughWalls != throughWalls)
            {
                continue;
            }

            var layer = 1 - shown.Pixel.Z;
            for (var index = shown.First; index < shown.First + shown.Count; index++)
            {
                AddShape(_controls[index], _placed[index], layer);
            }
        }

        var device = GraphicsDevice;
        device.DepthTestEnabled = true;
        device.DepthWriteEnable = true;
        device.DepthCompareFunction = throughWalls ? CompareOp.Always : CompareOp.GreaterOrEqual;
        device.ColorBlendEnabled = true;
        device.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        _sprites.End();
    }

    private void AddShape(Control control, RectangleF at, float layer)
    {
        if (at.Width <= 0)
        {
            return;
        }

        var style = control.ShownStyle;
        switch (control)
        {
            case TextBlock when style.Background.A > 0:
                _sprites.Draw(at, style.Background, 0, Vector2F.Zero, SpriteEffects.None, layer);
                break;
            case Badge:
                _sprites.Draw(at, style.BadgeBackground, 0, Vector2F.Zero, SpriteEffects.None, layer);
                break;
            case ProgressBar bar:
                _sprites.Draw(at, style.BarBackground, 0, Vector2F.Zero, SpriteEffects.None, layer);
                var filled = MathF.Round(at.Width * bar.Filled);
                if (filled > 0)
                {
                    _sprites.Draw(new RectangleF(at.X, at.Y, filled, at.Height), style.BarFill, 0, Vector2F.Zero,
                        SpriteEffects.None, layer);
                }

                break;
            case IconPresenter icon when IconOf(icon) is { } texture:
                _sprites.Draw(texture, at, null, Colors.White, 0, Vector2F.Zero, SpriteEffects.None, layer);
                break;
        }
    }

    private void DisposeDeviceResources()
    {
        _fonts?.Dispose();
        _sprites?.Dispose();
        _fonts = null;
        _sprites = null;
        DisposeTextBuffers();
    }
}
