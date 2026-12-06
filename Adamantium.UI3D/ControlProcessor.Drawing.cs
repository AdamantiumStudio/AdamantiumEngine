using Adamantium.Fonts;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.UI3D;

// What the controls draw goes into batches: the rectangles and pictures, written at their entities' depths so a nearer one
// covers a farther one; then the text, a call for each atlas, size and color, tested against them - those seen through
// walls first, then the rest.
public sealed partial class ControlProcessor : IDrawingContext, ILayoutContext
{
    // The system's interface font where a style names none, the first of these installed.
    private static readonly string[] WindowsFamilies = ["Segoe UI"];
    // "System Font" is the family San Francisco's own file names.
    private static readonly string[] MacFamilies = ["System Font", "Helvetica Neue", "Helvetica"];
    private static readonly string[] LinuxFamilies = ["Noto Sans", "DejaVu Sans", "Liberation Sans", "Cantarell", "Ubuntu"];

    // A rectangle or a picture a control drew, at its entity's depth.
    private struct QueuedShape
    {
        public RectangleF Rectangle;
        public Color Color;
        public Texture Picture;
        public float Depth;
        public bool ShowsThroughWalls;
    }

    // The glyphs of a frame's texts drawn alike - one atlas, size and color, behind walls or through them - drawn in one
    // call from a buffer of the frame's own: the last frame's may still be read.
    private sealed class TextGroup
    {
        public FontAtlas Atlas;
        public float FontSize;
        public Color Foreground;
        public bool ShowsThroughWalls;
        public FontItem[] Glyphs = new FontItem[256];
        public int Count;
        public Buffer<FontItem>[] Buffers;
    }

    private readonly List<QueuedShape> _shapes = [];
    private readonly List<TextGroup> _groups = [];
    private readonly Dictionary<string, Typeface> _typefaces = [];
    private SpriteBatch _sprites;
    private FontRenderer _fonts;
    private Typeface _systemTypeface;
    private bool _isSystemTypefaceLooked;
    // The entity whose controls draw now: their depth, and whether they are seen through walls.
    private float _depth;
    private bool _showsThroughWalls;

    float IDrawingContext.Scale => _scale;

    float ILayoutContext.Scale => _scale;

    IGraphicsDevice IDrawingContext.GraphicsDevice => GraphicsDevice;

    IAssetService ILayoutContext.Assets => Assets;

    void IDrawingContext.DrawRectangle(RectangleF rectangle, Color color)
    {
        if (rectangle.Width > 0 && rectangle.Height > 0 && color.A > 0)
        {
            Queue(rectangle, color, null);
        }
    }

    void IDrawingContext.DrawImage(Texture picture, RectangleF rectangle)
    {
        if (picture is { IsDisposed: false } && rectangle.Width > 0 && rectangle.Height > 0)
        {
            Queue(rectangle, Colors.White, picture);
        }
    }

    void IDrawingContext.DrawText(FrozenGlyphRun glyphs, Vector2F origin, Color color)
    {
        if (glyphs == null || glyphs.Count == 0)
        {
            return;
        }

        var group = GroupOf(glyphs.Atlas, glyphs.FontSize, color, _showsThroughWalls);
        if (group.Glyphs.Length < group.Count + glyphs.Count)
        {
            Array.Resize(ref group.Glyphs, Math.Max(group.Glyphs.Length * 2, group.Count + glyphs.Count));
        }

        // The depth the shapes under it get: the sprite batch takes 1 - depth and its shader gives back 1 - that.
        var depth = 1 - (1 - _depth);
        for (var index = 0; index < glyphs.Count; index++)
        {
            ref var glyph = ref group.Glyphs[group.Count + index];
            glyph = glyphs.Glyphs[index];
            glyph.ArrangeRect.X += origin.X;
            glyph.ArrangeRect.Y += origin.Y;
            glyph.Depth = depth;
        }

        group.Count += glyphs.Count;
    }

    Typeface ILayoutContext.TypefaceOf(string family)
    {
        if (string.IsNullOrEmpty(family))
        {
            if (!_isSystemTypefaceLooked)
            {
                _isSystemTypefaceLooked = true;
                _systemTypeface = FirstInstalled(OperatingSystem.IsWindows() ? WindowsFamilies
                    : OperatingSystem.IsMacOS() ? MacFamilies : LinuxFamilies);
            }

            return _systemTypeface;
        }

        if (!_typefaces.TryGetValue(family, out var typeface))
        {
            typeface = Typeface.LoadSystemFont(family);
            _typefaces[family] = typeface;
        }

        return typeface ?? ((ILayoutContext)this).TypefaceOf(null);
    }

    // Each shown control asked to draw itself at its entity's depth, then what they drew, in two batches.
    private void RenderAll()
    {
        _shapes.Clear();
        foreach (var group in _groups)
        {
            group.Count = 0;
        }

        foreach (var shown in _shown)
        {
            _depth = shown.Pixel.Z;
            _showsThroughWalls = shown.ShowsThroughWalls;
            for (var index = shown.First; index < shown.First + shown.Count; index++)
            {
                _controls[index].Render(this);
            }
        }

        var device = GraphicsDevice;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        var depthCompare = device.DepthCompareFunction;
        var blend = device.ColorBlendEnabled;
        var blendEquation = device.ColorBlendEquation;
        try
        {
            // Those seen through walls first, so nearer ones hidden behind walls still cover them; then the rest.
            DrawShapes(throughWalls: true);
            DrawTexts(throughWalls: true);
            DrawShapes(throughWalls: false);
            DrawTexts(throughWalls: false);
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

    private void Queue(RectangleF rectangle, Color color, Texture picture)
    {
        _shapes.Add(new QueuedShape
        {
            Rectangle = rectangle,
            Color = color,
            Picture = picture,
            Depth = _depth,
            ShowsThroughWalls = _showsThroughWalls,
        });
    }

    private void DrawShapes(bool throughWalls)
    {
        _sprites.Begin(new Vector2<double>(ActiveCamera.Width, ActiveCamera.Height));
        foreach (var shape in _shapes)
        {
            if (shape.ShowsThroughWalls != throughWalls)
            {
                continue;
            }

            var layer = 1 - shape.Depth;
            if (shape.Picture != null)
            {
                _sprites.Draw(shape.Picture, shape.Rectangle, null, shape.Color, 0, Vector2F.Zero, SpriteEffects.None,
                    layer);
            }
            else
            {
                _sprites.Draw(shape.Rectangle, shape.Color, 0, Vector2F.Zero, SpriteEffects.None, layer);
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

    private void DrawTexts(bool throughWalls)
    {
        var screen = Matrix4x4.CreateOrthoOffCenter<float>(0, ActiveCamera.Width, 0, ActiveCamera.Height, 0, 1);
        var slot = (int)(GraphicsDevice.CurrentFrame % Math.Max(1, GraphicsDevice.MaxFramesInFlight));
        foreach (var group in _groups)
        {
            if (group.Count == 0 || group.ShowsThroughWalls != throughWalls)
            {
                continue;
            }

            var buffer = BufferOf(group, slot);
            buffer.SetData(group.Glyphs.AsSpan(0, group.Count));
            _fonts.DrawLayoutDirect(SamplerStates.LinearFont, buffer, (uint)group.Count, group.Atlas, group.FontSize,
                group.Foreground, screen, 1f,
                depthCompare: group.ShowsThroughWalls ? CompareOp.Always : CompareOp.GreaterOrEqual,
                writesDepth: false);
        }
    }

    private TextGroup GroupOf(FontAtlas atlas, float fontSize, Color foreground, bool throughWalls)
    {
        foreach (var group in _groups)
        {
            if (group.Atlas == atlas && group.FontSize == fontSize && group.Foreground == foreground &&
                group.ShowsThroughWalls == throughWalls)
            {
                return group;
            }
        }

        var made = new TextGroup
        {
            Atlas = atlas,
            FontSize = fontSize,
            Foreground = foreground,
            ShowsThroughWalls = throughWalls,
            Buffers = new Buffer<FontItem>[Math.Max(1, GraphicsDevice.MaxFramesInFlight)],
        };
        _groups.Add(made);
        return made;
    }

    // The group's buffer for this frame, big enough for its glyphs.
    private Buffer<FontItem> BufferOf(TextGroup group, int slot)
    {
        var buffer = group.Buffers[slot];
        if (buffer == null || buffer.ElementCount < (ulong)group.Count)
        {
            if (buffer != null)
            {
                GraphicsDevice.AddToDeferDisposeQueue(buffer);
            }

            buffer = Buffer.Vertex.New<FontItem>(GraphicsDevice, (uint)group.Glyphs.Length,
                BufferMemoryUsage.UploadFromCpuToGpu);
            group.Buffers[slot] = buffer;
        }

        return buffer;
    }

    private static Typeface FirstInstalled(string[] families)
    {
        foreach (var family in families)
        {
            if (Typeface.LoadSystemFont(family) is { } typeface)
            {
                return typeface;
            }
        }

        return null;
    }

    private void DisposeDeviceResources()
    {
        _fonts?.Dispose();
        _sprites?.Dispose();
        _fonts = null;
        _sprites = null;
        foreach (var group in _groups)
        {
            foreach (var buffer in group.Buffers)
            {
                buffer?.Dispose();
            }
        }

        _groups.Clear();
    }
}
