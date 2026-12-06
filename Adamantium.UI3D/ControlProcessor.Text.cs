using Adamantium.Fonts;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.UI3D;

public sealed partial class ControlProcessor
{
    // The system's interface font where a style names none, the first of these installed.
    private static readonly string[] WindowsFamilies = ["Segoe UI"];
    // "System Font" is the family San Francisco's own file names.
    private static readonly string[] MacFamilies = ["System Font", "Helvetica Neue", "Helvetica"];
    private static readonly string[] LinuxFamilies = ["Noto Sans", "DejaVu Sans", "Liberation Sans", "Cantarell", "Ubuntu"];

    // A control's text as laid out, and its glyphs as the atlas had them when they were last taken.
    private sealed class ShownText
    {
        public TextLayout Layout;
        public Typeface Typeface;
        public string Text;
        public int Count;
        public float FontSize;
        public SizeF Size;
        public FrozenGlyphRun Run;
        public bool IsLaidOutAgain;
        public long SeenAt;
    }

    // The glyphs of a frame's texts drawn alike - one atlas, size and color, behind walls or through them - drawn in
    // one call from a buffer of the frame's own: the last frame's may still be read.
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

    private readonly Dictionary<Control, ShownText> _texts = [];
    private readonly Dictionary<string, Typeface> _typefaces = [];
    private readonly List<Control> _unseen = [];
    private readonly List<TextGroup> _groups = [];
    private Typeface _systemTypeface;
    private bool _isSystemTypefaceLooked;
    private long _frame;

    // The badge's number as text, made again only when it changes.
    private string CountText(Badge badge)
    {
        if (badge.Count == 0)
        {
            return null;
        }

        return _texts.TryGetValue(badge, out var shown) && shown.Count == badge.Count && shown.Text != null
            ? shown.Text
            : badge.Count.ToString();
    }

    // The size of a control's text laid out in its style; nothing for no text.
    private SizeF TextOf(Control control, string text, Style style)
    {
        if (string.IsNullOrEmpty(text) || TypefaceOf(style.FontFamily) is not { } typeface)
        {
            return default;
        }

        if (!_texts.TryGetValue(control, out var shown) || shown.Typeface != typeface)
        {
            shown?.Layout.Dispose();
            shown = new ShownText { Typeface = typeface, Layout = new TextLayout(typeface, typeface.Fonts[0]) };
            _texts[control] = shown;
        }

        shown.SeenAt = _frame;
        shown.Count = control is Badge badge ? badge.Count : 0;
        var fontSize = style.FontSize * _scale;
        if (shown.Text != text || shown.FontSize != fontSize)
        {
            var size = shown.Layout.ProcessText(text, fontSize, new Size<double>(double.NaN, double.NaN),
                TextWrapping.NoWrap, TextTrimming.None, HorizontalTextAlignment.Left, VerticalTextAlignment.Top);
            shown.Text = text;
            shown.FontSize = fontSize;
            shown.Size = new SizeF(MathF.Ceiling((float)size.Width), MathF.Ceiling((float)size.Height));
            shown.IsLaidOutAgain = true;
        }

        return shown.Size;
    }

    // The texts of the shown controls, each moved to its place and put at its entity's depth, a call for each group of
    // them drawn alike.
    private void DrawTexts()
    {
        foreach (var group in _groups)
        {
            group.Count = 0;
        }

        foreach (var shown in _shown)
        {
            for (var index = shown.First; index < shown.First + shown.Count; index++)
            {
                var control = _controls[index];
                if (control is (TextBlock or Badge) && _texts.TryGetValue(control, out var text) &&
                    text.SeenAt == _frame && text.Text != null)
                {
                    AddGlyphs(control, text, _placed[index], shown.Pixel.Z, shown.ShowsThroughWalls);
                }
            }
        }

        var screen = Matrix4x4.CreateOrthoOffCenter<float>(0, ActiveCamera.Width, 0, ActiveCamera.Height, 0, 1);
        var slot = (int)(GraphicsDevice.CurrentFrame % Math.Max(1, GraphicsDevice.MaxFramesInFlight));
        foreach (var group in _groups)
        {
            if (group.Count == 0)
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

    private void AddGlyphs(Control control, ShownText text, RectangleF placed, float depth, bool throughWalls)
    {
        if (text.Run == null || text.IsLaidOutAgain || text.Run.IsStale || text.Layout.NeedsGlyphRefresh)
        {
            text.Run = text.Layout.BuildGlyphRun(GraphicsDevice, null);
            text.IsLaidOutAgain = false;
        }

        var run = text.Run;
        if (run.Count == 0)
        {
            return;
        }

        var style = control.ShownStyle;
        var group = GroupOf(run.Atlas, run.FontSize, style.Foreground, throughWalls);
        if (group.Glyphs.Length < group.Count + run.Count)
        {
            Array.Resize(ref group.Glyphs, Math.Max(group.Glyphs.Length * 2, group.Count + run.Count));
        }

        var x = placed.X + PaddingOf(style);
        var y = placed.Y + PaddingOf(style);
        // The depth the shapes under it got: the sprite batch takes 1 - depth and its shader gives back 1 - that.
        var sameDepth = 1 - (1 - depth);
        for (var index = 0; index < run.Count; index++)
        {
            ref var glyph = ref group.Glyphs[group.Count + index];
            glyph = run.Glyphs[index];
            glyph.ArrangeRect.X += x;
            glyph.ArrangeRect.Y += y;
            glyph.Depth = sameDepth;
        }

        group.Count += run.Count;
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

    private Typeface TypefaceOf(string family)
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

        return typeface ?? TypefaceOf(null);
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

    // The texts of controls not shown this frame are let go of; the next frame counts afresh.
    private void ForgetUnshownTexts()
    {
        foreach (var (control, shown) in _texts)
        {
            if (shown.SeenAt != _frame)
            {
                _unseen.Add(control);
            }
        }

        foreach (var control in _unseen)
        {
            _texts[control].Layout.Dispose();
            _texts.Remove(control);
        }

        _unseen.Clear();
        _frame++;
    }

    private void ForgetTexts()
    {
        foreach (var shown in _texts.Values)
        {
            shown.Layout.Dispose();
        }

        _texts.Clear();
    }

    private void DisposeTextBuffers()
    {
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
