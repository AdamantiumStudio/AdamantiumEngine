using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Core;
using Adamantium.Fonts;
using Adamantium.Fonts.Shaping;
using Adamantium.Fonts.Text;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts.Layout;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Fonts;

public class TextLayout : DisposableObject
{
    private readonly GlyphRunShaper _shaper;
    private readonly LineComposer _composer;
    private readonly GlyphQuadBuilder _quads = new();
    private LaidOutText _laid;
    private GlyphOutline _glyphOutline;
    private GlyphShadow _glyphShadow;
    private GlyphGlow _glyphGlow;
    private GlyphReflection _glyphReflection;
    private TextNavigator _navigator;
    private TextLayoutOptions _laidOutOptions;
    private TextRenderingParameters _previousRenderingParameters;
    private AttributedText _attributed;
    private TextComposition _composition = TextComposition.Default;
    private FontFallback _fallback;
    private bool _fallbackSet;
    private bool _textUpdated;

    public Guid Guid { get; }

    public Typeface Typeface { get; }
    public IFont Font { get; }

    public uint ElementsCount => _quads.ElementsCount;

    public Size<double> CalculatedLayoutSize { get; private set; }

    /// <summary>
    /// Emits a zero-width glyph for each newline, so a text editor can place the caret there. Skipped by rendering; off
    /// by default.
    /// </summary>
    public bool EmitNewlineCarets { get; set; }

    /// <summary>
    /// How many spaces wide a tab stop is: a tab moves the pen to the next multiple of that width from the line's
    /// start. 4 by default.
    /// </summary>
    public int TabSize { get; set; } = 4;

    /// <summary>
    /// Where tabs stop, in the layout's units from the start of the line, each with how the text after it lines up
    /// and what fills the gap; past the last of them, and when there are none, a tab stops every
    /// <see cref="TabSize"/> spaces.
    /// </summary>
    public IReadOnlyList<TabStop> TabStops { get; set; }

    /// <summary>
    /// Which way the text's paragraphs run: left to right, right to left, or <see cref="TextDirection.Auto"/> (the
    /// default), each paragraph by its first strong character. Right-to-left text inside runs right to left either way,
    /// by the Unicode Bidirectional Algorithm.
    /// </summary>
    public TextDirection Direction { get; set; } = TextDirection.Auto;

    /// <summary>How the lines are composed, as one value: <see cref="Hyphens"/>, <see cref="WordSpacing"/>,
    /// <see cref="LastLineAlignment"/> and the rest of the settings <see cref="TextComposition"/> holds, which read and
    /// write it. <see cref="TextComposition.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public TextComposition Composition
    {
        get => _composition;
        set => _composition = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <inheritdoc cref="TextComposition.Hyphens"/>
    public Hyphens Hyphens
    {
        get => _composition.Hyphens;
        set => Compose(_composition.Hyphens, value, static (c, v) => c with { Hyphens = v });
    }

    /// <inheritdoc cref="TextComposition.HyphenLimit"/>
    public int HyphenLimit
    {
        get => _composition.HyphenLimit;
        set => Compose(_composition.HyphenLimit, value, static (c, v) => c with { HyphenLimit = v });
    }

    /// <inheritdoc cref="TextComposition.LineBreaking"/>
    public LineBreaking LineBreaking
    {
        get => _composition.LineBreaking;
        set => Compose(_composition.LineBreaking, value, static (c, v) => c with { LineBreaking = v });
    }

    /// <inheritdoc cref="TextComposition.OpticalMarginAlignment"/>
    public bool OpticalMarginAlignment
    {
        get => _composition.OpticalMarginAlignment;
        set => Compose(_composition.OpticalMarginAlignment, value, static (c, v) => c with { OpticalMarginAlignment = v });
    }

    /// <summary>
    /// The first characters of the text set large across its first lines, the lines running beside them; null (the
    /// default) for none. Text wrapped by <see cref="TextWrapping.WrapByWords"/> only, starting left to right.
    /// </summary>
    public DropCap DropCap { get; set; }

    /// <summary>
    /// The frames text wrapped by <see cref="TextWrapping.WrapByWords"/> flows through in turn, in the text area's
    /// units: columns side by side, or frames anywhere, as InDesign threads them. A frame holds as many lines of the
    /// layout's font as its height takes, at least one, on rows of that font's line height - a line of larger text
    /// runs into the row below; what does not fit into the last frame is not laid out (<see cref="OversetIndex"/>).
    /// Null (the default) lays the text out in the text area.
    /// </summary>
    public IReadOnlyList<RectangleF> Frames { get; set; }

    /// <summary>
    /// Areas the text of <see cref="Frames"/> flows around, in the same units: a row holds a line in each part of its
    /// frame none of them covers that is wide enough, in the order the text reads; past a row they leave too little of,
    /// the text goes on where the first of them across it ends.
    /// </summary>
    public IReadOnlyList<RectangleF> Exclusions { get; set; }

    /// <summary>
    /// A shape the text is set inside, in the units of <see cref="Frames"/>: a row holds a line in each stretch of its
    /// frame that is inside the shape all the way down the row and wide enough, in the order the text reads - a circle
    /// fills with lines short at its top and bottom, long across its middle; a ring's hole is left empty. Without
    /// <see cref="Frames"/> the shape's bounds are the frame; what does not fit it is overset. Text wrapped by words,
    /// in horizontal lines; text otherwise laid out stays in the shape's bounds. Null, the default, for none.
    /// </summary>
    public TextShape Shape { get; set; }

    /// <summary>Shapes the text of <see cref="Frames"/> flows round, as it flows round <see cref="Exclusions"/>: a row
    /// keeps out of every stretch any of them reaches down the row. Horizontal lines only.</summary>
    public IReadOnlyList<TextShape> ExclusionShapes { get; set; }

    /// <summary>The index of the first character <see cref="Frames"/> had no room for; the text's length when all of
    /// it was laid out.</summary>
    public int OversetIndex { get; private set; }

    /// <summary>The index in <see cref="Frames"/> of the frame a line stands in; -1 without frames.</summary>
    public int GetLineFrame(int lineIndex) =>
        _laid?.LineFrames is { } frames && lineIndex >= 0 && lineIndex < frames.Length ? frames[lineIndex] : -1;

    /// <summary>
    /// Which way lines run: across (the default), or down and stacked from right to left. A vertical line is as long as
    /// the text area is high, and the lines fill its width from the right; <see cref="HorizontalTextAlignment"/> places
    /// text along each line (<see cref="HorizontalTextAlignment.Left"/> at its top) and
    /// <see cref="VerticalTextAlignment"/> places the lines across the area (<see cref="VerticalTextAlignment.Top"/> at
    /// its right). Underlines run right of vertical lines, strikethroughs down their middle. Drop caps, carets and hit
    /// testing are for horizontal text only.
    /// </summary>
    public WritingMode WritingMode { get; set; }

    /// <inheritdoc cref="TextComposition.WordSpacing"/>
    public SpacingRange WordSpacing
    {
        get => _composition.WordSpacing;
        set => Compose(_composition.WordSpacing, value, static (c, v) => c with { WordSpacing = v });
    }

    /// <inheritdoc cref="TextComposition.LetterSpacing"/>
    public SpacingRange LetterSpacing
    {
        get => _composition.LetterSpacing;
        set => Compose(_composition.LetterSpacing, value, static (c, v) => c with { LetterSpacing = v });
    }

    /// <inheritdoc cref="TextComposition.GlyphScaling"/>
    public SpacingRange GlyphScaling
    {
        get => _composition.GlyphScaling;
        set => Compose(_composition.GlyphScaling, value, static (c, v) => c with { GlyphScaling = v });
    }

    /// <inheritdoc cref="TextComposition.JustificationAlternates"/>
    public bool JustificationAlternates
    {
        get => _composition.JustificationAlternates;
        set => Compose(_composition.JustificationAlternates, value, static (c, v) => c with { JustificationAlternates = v });
    }

    /// <inheritdoc cref="TextComposition.Kashidas"/>
    public bool Kashidas
    {
        get => _composition.Kashidas;
        set => Compose(_composition.Kashidas, value, static (c, v) => c with { Kashidas = v });
    }

    /// <inheritdoc cref="TextComposition.SpacingTrim"/>
    public TextSpacingTrim SpacingTrim
    {
        get => _composition.SpacingTrim;
        set => Compose(_composition.SpacingTrim, value, static (c, v) => c with { SpacingTrim = v });
    }

    /// <inheritdoc cref="TextComposition.HangingPunctuation"/>
    public HangingPunctuation HangingPunctuation
    {
        get => _composition.HangingPunctuation;
        set => Compose(_composition.HangingPunctuation, value, static (c, v) => c with { HangingPunctuation = v });
    }

    /// <inheritdoc cref="TextComposition.LastLineAlignment"/>
    public HorizontalTextAlignment LastLineAlignment
    {
        get => _composition.LastLineAlignment;
        set => Compose(_composition.LastLineAlignment, value, static (c, v) => c with { LastLineAlignment = v });
    }

    /// <inheritdoc cref="TextComposition.SingleWordJustification"/>
    public HorizontalTextAlignment SingleWordJustification
    {
        get => _composition.SingleWordJustification;
        set => Compose(_composition.SingleWordJustification, value, static (c, v) => c with { SingleWordJustification = v });
    }

    private void Compose<T>(T current, T value, Func<TextComposition, T, TextComposition> with)
    {
        if (!EqualityComparer<T>.Default.Equals(current, value))
        {
            _composition = with(_composition, value);
        }
    }

    /// <summary>Space added after each character, in thousandths of an em, as InDesign's tracking; negative draws the
    /// letters closer. 0 by default; <see cref="TextAttributes.Tracking"/> sets it for a range. Cursive scripts, such
    /// as Arabic, are never tracked.</summary>
    public double Tracking { get; set; }

    /// <summary>Where the space between two letters comes from: the font's pairs (the default), the letters' outlines,
    /// as InDesign's optical kerning, or neither. <see cref="TextAttributes.Kerning"/> sets it for a range.</summary>
    public TextKerning Kerning { get; set; }

    /// <summary>The grid the lines' baselines stand on (<see cref="Fonts.BaselineGrid"/>); null, the default, keeps
    /// them where their heights put them.</summary>
    public BaselineGrid BaselineGrid { get; set; }

    /// <summary>How far apart the baselines of lines are, in the layout's units, as WPF's line height: the extra room
    /// over the font's own line height (or what it lacks) is split above and below the text. NaN (the default) takes
    /// the font's. <see cref="LineStacking"/> says whether larger text still raises its line.</summary>
    public double LineHeight { get; set; } = double.NaN;

    /// <summary>Whether a line holding text of a larger size or a taller object grows to take it (the default; text of
    /// the layout's size in another face keeps the set height), or every line is exactly <see cref="LineHeight"/> high,
    /// larger text running into the lines around it.</summary>
    public LineStackingStrategy LineStacking { get; set; } = LineStackingStrategy.MaxHeight;

    /// <summary>Space added between lines, in the layout's units, below every line but the last; 0 by default. A
    /// negative one draws lines closer, down to a pitch of one unit.</summary>
    public double LineSpacing { get; set; }

    /// <summary>Where the text's box starts and ends, as WinUI's: <see cref="TextLineBounds.Full"/> (the default) takes
    /// whole lines; the others trim the first line to the top of its capitals or the last to its baseline, so the
    /// size, and a vertical alignment, take only that. Horizontal text in one area: text laid into
    /// <see cref="Frames"/> keeps whole lines.</summary>
    public TextLineBounds LineBounds { get; set; }

    /// <summary>The most lines laid out; 0 (the default) for any number. What does not fit is not laid out
    /// (<see cref="OversetIndex"/>), or, with trimming, the last line ends in an ellipsis. A drop cap taller than the
    /// most lines is not set.</summary>
    public int MaxLines { get; set; }

    /// <summary>Whether text wrapped by <see cref="TextWrapping.WrapByWords"/> takes the narrowest width that keeps its
    /// lines - as many as <see cref="MaxLines"/>, or else as wrapping at the full width gives - so they come out about
    /// equally long; the lines are aligned in the full width. A width counts only when every word fits its line whole -
    /// none broken by hyphenation - and the lines fit the area's height, so nothing is trimmed that would not be anyway.
    /// Off by default. Horizontal text of up to 10 lines in one area without a drop cap: it lays the text out about a
    /// dozen times, so it is meant for short text such as a command's label or a heading.</summary>
    public bool BalanceLines { get; set; }

    /// <summary>
    /// The text's language, a BCP 47 tag such as "ru" or "en-GB", for ranges whose attributes name none: picks the
    /// hyphenation patterns, the font's localized glyph forms and the fallback fonts. Null when unknown.
    /// </summary>
    public string Language { get; set; }

    /// <summary>
    /// Where a character the text's font lacks is drawn from: the operating system's fallback fonts unless set; null
    /// draws the font's own missing-glyph box instead.
    /// </summary>
    public FontFallback Fallback
    {
        get => _fallbackSet ? _fallback : FontFallback.System;
        set
        {
            _fallback = value;
            _fallbackSet = true;
        }
    }

    /// <summary>
    /// True to never wait for a fallback font's file to be parsed: a character whose font is still loading takes the
    /// room of the text font's missing glyph and draws nothing, <see cref="HasPendingFonts"/> turns true, and the file
    /// parses on a worker that raises <see cref="TypefaceStore.Loaded"/>; the text is laid out again then. False (the
    /// default) waits, as a render with no next frame must.
    /// </summary>
    public bool LoadFontsInBackground { get; set; }

    /// <summary>True when the last layout drew some characters without their font, which was still loading
    /// (<see cref="LoadFontsInBackground"/>).</summary>
    public bool HasPendingFonts { get; private set; }

    /// <summary>How many characters the last layout set as its <see cref="DropCap"/>; 0 when it drew none - for a text
    /// the drop cap cannot start (<see cref="Fonts.DropCap.Length"/>) or one laid out where it has no place.</summary>
    public int DropCapLength => _laid?.DropCapEnd ?? 0;

    /// <summary>Where the text last laid out ends down the layout, not rounded: below its last line, the lines its
    /// <see cref="DropCap"/> stands across and the room its last paragraph's <see cref="ParagraphAttributes.BorderBottom"/>
    /// takes; 0 before any layout.</summary>
    public double TextBottom => _laid?.TextBottom ?? 0;

    /// <summary>The width the widest line of the text last laid out needs, not rounded: from its start to its last letter,
    /// with its paragraph's indents and margins, whatever the alignment, no wider than the area. Laid out again to this
    /// width, the lines break where they did - a wrapping block can stand as wide as its words. Text broken
    /// <see cref="LineBreaking.Paragraph"/> at a time or set with a <see cref="DropCap"/> could break otherwise: for it,
    /// the width laid to. Along the lines, down them in vertical text; 0 for text wrapped through <see cref="Frames"/> or
    /// a <see cref="Shape"/>, and before any layout.</summary>
    public double LongestLineWidth => _laid?.LongestLineWidth ?? 0;

    public TextRenderingParameters RenderingParameters { get; private set; }

    public FontAtlas FontAtlas => _quads.FontAtlas;

    public string Text { get; private set; }

    public float FontSize { get; private set; }

    public Size<double> RealTextDimensions { get; private set; }

    /// <summary>The attributed text last laid out; null when it was a plain string.</summary>
    public AttributedText AttributedText => _attributed;

    /// <summary>What laying out one string allocates, by stage. Cumulative.</summary>
    public static long TranslateBytes;
    public static long FeatureBytes;
    public static long WordLoopBytes;
    public static long TailBytes;
    public static int ProcessCount;

    /// <summary>Grows each time the text is laid out anew, or its glyph effects change, so whoever keeps this layout can
    /// tell its glyphs changed when its text and size did not: a new last-line alignment, kashidas switched off, a
    /// shadow put on.</summary>
    public int Revision { get; private set; }

    /// <summary>The atlas and the <see cref="Revision"/> the layout's glyphs were last asked of: a renderer that put them
    /// there marks it, and asks again only when either changed - a text redrawn each frame where it moved costs a
    /// comparison, not a lookup.</summary>
    public (FontAtlas Atlas, int Revision) GlyphsAsked { get; set; }

    public TextLayout(Typeface typeface, IFont font)
    {
        Guid = Guid.NewGuid();
        Typeface = typeface;
        Font = font;
        _shaper = new GlyphRunShaper(font);
        _composer = new LineComposer(font, _shaper);
        _navigator = new TextNavigator(new LaidOutText { Font = font, Glyphs = null, DotGlyph = _composer.DotGlyph });
    }

    public GlyphWordData[] GetTextData()
    {
        return (_laid?.Glyphs ?? []).ToArray();
    }

    /// <summary>The glyphs laid out last, with the marks over each, as <see cref="GlyphCluster"/>s, line by line and in
    /// their order on each - what text put along a path moves one by one (<see cref="TextAlongPath"/>).</summary>
    public GlyphCluster[] GetClusters()
    {
        var laid = _laid;
        return GlyphCluster.Of(laid?.Glyphs ?? [], laid?.Text?.Length ?? 0);
    }

    /// <summary>Takes how <paramref name="other"/> lays and draws its text - spacing, lines, language, fallback, glyph
    /// effects and the rest of its settings, not its text, frames, exclusions or drop cap - for another text laid out
    /// alike: a part of it, cut short.</summary>
    public void CopySettingsFrom(TextLayout other)
    {
        EmitNewlineCarets = other.EmitNewlineCarets;
        TabSize = other.TabSize;
        TabStops = other.TabStops;
        Direction = other.Direction;
        Composition = other.Composition;
        Hyphens = other.Hyphens;
        HyphenLimit = other.HyphenLimit;
        LineBreaking = other.LineBreaking;
        OpticalMarginAlignment = other.OpticalMarginAlignment;
        WritingMode = other.WritingMode;
        WordSpacing = other.WordSpacing;
        LetterSpacing = other.LetterSpacing;
        GlyphScaling = other.GlyphScaling;
        JustificationAlternates = other.JustificationAlternates;
        Kashidas = other.Kashidas;
        SpacingTrim = other.SpacingTrim;
        HangingPunctuation = other.HangingPunctuation;
        LastLineAlignment = other.LastLineAlignment;
        SingleWordJustification = other.SingleWordJustification;
        Tracking = other.Tracking;
        Kerning = other.Kerning;
        BaselineGrid = other.BaselineGrid;
        LineHeight = other.LineHeight;
        LineStacking = other.LineStacking;
        LineSpacing = other.LineSpacing;
        LineBounds = other.LineBounds;
        MaxLines = other.MaxLines;
        BalanceLines = other.BalanceLines;
        Language = other.Language;
        Fallback = other.Fallback;
        LoadFontsInBackground = other.LoadFontsInBackground;
        GlyphOutline = other.GlyphOutline;
        GlyphShadow = other.GlyphShadow;
        GlyphGlow = other.GlyphGlow;
        GlyphReflection = other.GlyphReflection;
    }

    public Size<double> ProcessText(string text,
        double fontSize,
        Size<double> textArea,
        TextWrapping textWrapping,
        TextTrimming textTrimming,
        HorizontalTextAlignment horizontalTextAlignment,
        VerticalTextAlignment verticalTextAlignment,
        bool justifyLastLine = false)
    {
        var @params = Parameters(textArea, textWrapping, textTrimming, horizontalTextAlignment, verticalTextAlignment,
            justifyLastLine);
        var options = Snapshot();

        if (_attributed == null && Text == text && MathHelper.Scalar.IsZero(FontSize - fontSize)
            && _previousRenderingParameters == @params && options.LaysOutLike(_laidOutOptions))
        {
            return CalculatedLayoutSize;
        }

        _attributed = null;
        Text = text;
        FontSize = (float)fontSize;
        _previousRenderingParameters = @params;

        _textUpdated = true;
        return Lay(text, fontSize, @params, options);
    }

    /// <summary>Lays out text whose ranges carry their own features, language, colors, background and lines.</summary>
    public Size<double> ProcessText(AttributedText text,
        double fontSize,
        Size<double> textArea,
        TextWrapping textWrapping,
        TextTrimming textTrimming,
        HorizontalTextAlignment horizontalTextAlignment,
        VerticalTextAlignment verticalTextAlignment,
        bool justifyLastLine = false)
    {
        var @params = Parameters(textArea, textWrapping, textTrimming, horizontalTextAlignment, verticalTextAlignment,
            justifyLastLine);

        _attributed = text;
        Text = text.Text;
        FontSize = (float)fontSize;
        _previousRenderingParameters = @params;

        _textUpdated = true;
        return ProcessText(text.Text, fontSize, @params);
    }

    public Size<double> ProcessText(string text, double fontSize, TextRenderingParameters renderingParameters)
    {
        return Lay(text, fontSize, renderingParameters, Snapshot());
    }

    /// <summary>Takes glyphs the caller has already placed instead of laying out a string: each is drawn from its pen
    /// position, at <paramref name="fontSize"/>, with nothing shaped, broken into lines or snapped to the pixel grid - a
    /// page that zooms keeps every glyph where its document put it. Returns the size from the origin to the right and
    /// bottom of the ink.</summary>
    public Size<double> ProcessGlyphs(IReadOnlyList<PositionedGlyph> glyphs, double fontSize)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        if (!double.IsFinite(fontSize) || fontSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "A size above zero.");
        }

        var scale = fontSize / Font.UnitsPerEm;
        var placed = new List<GlyphWordData>(glyphs.Count);
        double right = 0;
        double bottom = 0;
        for (var i = 0; i < glyphs.Count; i++)
        {
            var at = glyphs[i];
            // A glyph at no point is drawn nowhere: it would make the whole run's size no number.
            if (!double.IsFinite(at.X) || !double.IsFinite(at.Y))
            {
                continue;
            }

            var glyph = Font.GetGlyphByIndex(at.Index);
            var rect = TextGeometry.PlacedGlyphRect(Font, glyph, at.X, at.Y, scale);
            placed.Add(new GlyphWordData(glyph, PlacedSymbol, rect, i, 0)
            {
                Font = Font,
                FontSize = fontSize,
                PenX = at.X,
                Advance = Font.GetAdvanceWidth(glyph.Index) * scale,
                Placed = true,
            });
            right = Math.Max(right, rect.Right);
            bottom = Math.Max(bottom, rect.Bottom);
        }

        _attributed = null;
        Text = new string(PlacedSymbol, glyphs.Count);
        FontSize = (float)fontSize;
        _laidOutOptions = Snapshot();
        OversetIndex = glyphs.Count;
        HasPendingFonts = false;
        var size = new Size<double>(right, bottom);
        Publish(new LaidOutText
        {
            Text = Text,
            FontSize = fontSize,
            Font = Font,
            Options = _laidOutOptions,
            RenderingParameters = RenderingParameters,
            Glyphs = placed,
            DotGlyph = _composer.DotGlyph,
            Size = size,
            RealTextDimensions = size,
        });
        _quads.Clear();
        CalculatedLayoutSize = size;
        RealTextDimensions = size;
        _textUpdated = true;
        // Nothing was laid out from a string: a ProcessText after this lays out its text afresh, whatever it asks.
        _laidOutOptions = null;
        return size;
    }

    // What a placed glyph stands for in the text: it came with no character.
    private const char PlacedSymbol = '�';

    /// <summary>Whether the paragraph holding UTF-16 <paramref name="index"/> of the text last laid out runs right to
    /// left: its lines start on the right, where <see cref="HorizontalTextAlignment.Left"/> puts them.</summary>
    public bool IsRightToLeftParagraph(int index)
    {
        return TextParagraphs.IsRightToLeftParagraph(_laid?.Paragraphs, Text,
            _laidOutOptions?.Direction ?? TextDirection.Auto, index);
    }

    /// <summary>The glyphs the laid-out text draws, each with its font, the trimming ellipsis included: what the atlas
    /// has to hold for it.</summary>
    public IEnumerable<(IFont Font, Glyph Glyph)> GetGlyphs() => _quads.GetGlyphs(_laid);

    /// <summary>Glyphs have landed in the atlas since this block built its quads; the render side rebuilds on this.</summary>
    public bool NeedsGlyphRefresh => _quads.NeedsGlyphRefresh;

    /// <summary>Re-run the quad build against the atlas as it stands now (see <see cref="NeedsGlyphRefresh"/>), for the
    /// same <see cref="QuadWindow"/>.</summary>
    public void RefreshGlyphs(IGraphicsDevice graphicsDevice)
    {
        _textUpdated = true;
        Update(graphicsDevice, QuadWindow);
    }

    /// <summary>The part of the layout, in its own units, the last <see cref="Update(IGraphicsDevice, RectangleF?)"/>
    /// built quads for; null when it built them for all of it.</summary>
    public RectangleF? QuadWindow => _quads.Window;

    /// <summary>How many glyphs the text last laid out takes, drawn or not.</summary>
    public int GlyphCount => _laid?.Glyphs?.Count ?? 0;

    /// <summary>This block's atlas, created on first use and again when its device is gone.</summary>
    public FontAtlas EnsureAtlas(IGraphicsDevice graphicsDevice) => _quads.EnsureAtlas(graphicsDevice);

    /// <summary>Builds the quads of every glyph the text draws.</summary>
    public void Update(IGraphicsDevice graphicsDevice) => Update(graphicsDevice, null);

    /// <summary>Builds the quads of only the glyphs in <paramref name="window"/>, in the layout's units, and asks the atlas
    /// for only theirs: a long text scrolled through a viewport costs what the viewport shows. Across the lines a glyph
    /// is in it by its line - a line in it is drawn whole, and none of a line outside it, however far its ink reaches;
    /// along them, and down vertical lines, by its ink. Null builds them all.</summary>
    public void Update(IGraphicsDevice graphicsDevice, RectangleF? window)
    {
        // Built before its first measure (a popup built ahead of its layout pass): retried next frame.
        var laid = _laid;
        if (!_textUpdated || laid?.Glyphs == null) return;

        _quads.Build(graphicsDevice, laid, window, new GlyphEffectDefaults(GlyphOutline, GlyphShadow, GlyphGlow,
            GlyphReflection));
        _textUpdated = true;
    }

    /// <summary>A line round every glyph of text that sets none of its own (<see cref="TextAttributes.Outline"/>); null
    /// for none. Read when the quads are built; a change moves <see cref="Revision"/> on.</summary>
    public GlyphOutline GlyphOutline
    {
        get => _glyphOutline;
        set => Revise(ref _glyphOutline, value);
    }

    /// <summary>A shadow under every glyph of text that sets none of its own (<see cref="TextAttributes.Shadow"/>); null
    /// for none. Read when the quads are built; a change moves <see cref="Revision"/> on.</summary>
    public GlyphShadow GlyphShadow
    {
        get => _glyphShadow;
        set => Revise(ref _glyphShadow, value);
    }

    /// <summary>A glow round every glyph of text that sets none of its own (<see cref="TextAttributes.Glow"/>); null for
    /// none. Read when the quads are built; a change moves <see cref="Revision"/> on.</summary>
    public GlyphGlow GlyphGlow
    {
        get => _glyphGlow;
        set => Revise(ref _glyphGlow, value);
    }

    /// <summary>A reflection below every glyph of text that sets none of its own (<see cref="TextAttributes.Reflection"/>);
    /// null for none. Read when the quads are built; a change moves <see cref="Revision"/> on.</summary>
    public GlyphReflection GlyphReflection
    {
        get => _glyphReflection;
        set => Revise(ref _glyphReflection, value);
    }

    /// <summary>Whether any glyph of the text wears an outline, a shadow, a glow or a reflection that draws - the
    /// layout's own, or one a stretch of it sets.</summary>
    public bool HasGlyphEffects
    {
        get
        {
            if (DrawsAny(GlyphOutline, GlyphShadow, GlyphGlow, GlyphReflection))
            {
                return true;
            }

            if (_laid?.Glyphs is not { } glyphs)
            {
                return false;
            }

            foreach (var word in glyphs)
            {
                if (word.Attributes is { } attributes &&
                    DrawsAny(attributes.Outline, attributes.Shadow, attributes.Glow, attributes.Reflection))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static bool DrawsAny(GlyphOutline outline, GlyphShadow shadow, GlyphGlow glow, GlyphReflection reflection) =>
        GlyphQuadBuilder.Draws(outline) || GlyphQuadBuilder.Draws(shadow) || GlyphQuadBuilder.Draws(glow) ||
        GlyphQuadBuilder.Draws(reflection);

    private void Revise<T>(ref T field, T value) where T : class
    {
        if (Equals(field, value))
        {
            return;
        }

        field = value;
        Revision++;
        _textUpdated = true;
    }

    /// <summary>A frozen copy of the shaped glyphs (call after <see cref="Update(IGraphicsDevice)"/>), so the render thread never reads
    /// this layout while it is reshaped.</summary>
    public FrozenGlyphRun SnapshotGlyphs() => _quads.Snapshot(FontSize);

    /// <summary><see cref="Update(IGraphicsDevice, RectangleF?)"/> and <see cref="SnapshotGlyphs"/> as one step, so two
    /// callers building different windows of this layout on different threads never freeze each other's.</summary>
    public FrozenGlyphRun BuildGlyphRun(IGraphicsDevice graphicsDevice, RectangleF? window)
    {
        lock (_quads)
        {
            Update(graphicsDevice, window);
            return _quads.Snapshot(FontSize);
        }
    }

    /// <summary>The text as it is laid out now, for a frame to draw after the layout has been laid out again.</summary>
    public LaidText Laid => new(_laid);

    /// <summary>The glyphs of <paramref name="laid"/> in <paramref name="window"/>, whatever the layout has been laid
    /// out to since: a text measured again for the next frame is still drawn as the frame before recorded it.</summary>
    public FrozenGlyphRun BuildGlyphRun(IGraphicsDevice graphicsDevice, RectangleF? window, LaidText laid)
    {
        if (laid.Text?.Glyphs == null)
        {
            return BuildGlyphRun(graphicsDevice, window);
        }

        lock (_quads)
        {
            _quads.Build(graphicsDevice, laid.Text, window, new GlyphEffectDefaults(GlyphOutline, GlyphShadow, GlyphGlow,
                GlyphReflection));
            return _quads.Snapshot((float)laid.Text.FontSize);
        }
    }

    /// <summary>Where the caret stands before each UTF-16 character of <see cref="Text"/>, and after the last one.
    /// Characters drawn by one glyph, such as a ligature, share its width.</summary>
    public CaretStop[] GetCaretStops() => _navigator.GetCaretStops();

    /// <summary>How many visual lines the text takes.</summary>
    public int LineCount => _navigator.LineCount;

    /// <summary>A visual line: the characters it shows and where it stands.</summary>
    public TextLineMetrics GetLine(int lineIndex) => _navigator.GetLine(lineIndex);

    /// <summary>Rectangles covering a UTF-16 range, one per piece of each visual line it spans, as high as the line -
    /// the drop cap's characters as high as all the lines it spans: for selection, search hits, backgrounds.</summary>
    public IReadOnlyList<RectangleF> GetRangeRects(int start, int end) => _navigator.GetRangeRects(start, end);

    /// <summary>Backgrounds and lines of the attributed text last laid out, its paragraphs' borders among them: draw the
    /// backgrounds under the glyphs and the lines over them.</summary>
    public IReadOnlyList<TextAdornment> GetAdornments() => _navigator.GetAdornments();

    /// <summary>The objects of the text last laid out, in text order; one trimmed away or past the last line is left
    /// out. Objects are set in horizontal text only: vertical text has none.</summary>
    public IReadOnlyList<TextInlineObject> GetInlineObjects() => _navigator.GetInlineObjects();

    /// <summary>The next place the caret may stand after <paramref name="index"/>: the end of the grapheme there, so an
    /// emoji or a letter with its marks is one step.</summary>
    public int NextCaretStop(int index) => _navigator.NextCaretStop(index);

    public int PreviousCaretStop(int index) => _navigator.PreviousCaretStop(index);

    /// <summary>The word, run of spaces or punctuation mark at <paramref name="index"/>, as a double click selects it.</summary>
    public (int Start, int End) GetWordAt(int index) => _navigator.GetWordAt(index);

    /// <summary>The start of the next word after <paramref name="index"/>, past any spaces: where Ctrl+Right goes.</summary>
    public int NextWordStop(int index) => _navigator.NextWordStop(index);

    /// <summary>The start of the word before <paramref name="index"/>: where Ctrl+Left goes.</summary>
    public int PreviousWordStop(int index) => _navigator.PreviousWordStop(index);

    /// <summary>The caret one word to the right or left on the screen, as Ctrl+arrows move it: stepped as
    /// <see cref="MoveVisually"/> steps it until it stands where a word or a mark starts (its left edge in left-to-right
    /// text, its right edge in right-to-left), or at the end of the text. In mixed text it follows the screen, where
    /// <see cref="NextWordStop"/> follows the reading order.</summary>
    public CaretPosition MoveWordVisually(CaretPosition from, bool toRight) => _navigator.MoveWordVisually(from, toRight);

    /// <summary>The grapheme nearest to a point in layout coordinates, and where a click there puts the caret. Down
    /// vertical lines the point is where the text is shown, as <see cref="GetRangeRects"/> gives it.</summary>
    public TextHit HitTest(double x, double y) => _navigator.HitTest(x, y);

    /// <summary>The grapheme nearest to a place along a visual line, as <see cref="GetCaretPoint"/> gives it: where the
    /// caret goes on the line before or after, keeping its column.</summary>
    public TextHit HitTestLine(int lineIndex, double x) => _navigator.HitTestLine(lineIndex, x);

    /// <summary>The line the caret goes to from <paramref name="lineIndex"/> one row down or up, keeping its column
    /// <paramref name="x"/>: the next one, or, where lines stand side by side around an exclusion, the one of the next
    /// row nearest to <paramref name="x"/>; -1 past the first or the last row.</summary>
    public int GetLineBeyond(int lineIndex, double x, bool below) => _navigator.GetLineBeyond(lineIndex, x, below);

    /// <summary>Where the caret stands for a position along its visual line, and on which line. The X runs along the
    /// line - down a vertical one.</summary>
    public (double X, int LineIndex) GetCaretPoint(CaretPosition position) => _navigator.GetCaretPoint(position);

    /// <summary>The caret for a position where the text is shown: across the whole of its line, <paramref name="thickness"/>
    /// along it - a bar on a horizontal line, a dash down a vertical one; before or after a character of the drop cap,
    /// across all the lines the drop cap spans.</summary>
    public RectangleF GetCaretRect(CaretPosition position, double thickness) => _navigator.GetCaretRect(position, thickness);

    /// <summary>The caret position one grapheme to the left or the right of <paramref name="from"/> on screen, whichever
    /// way the text there runs; past a line's edge, the nearer edge of the line the reading goes on to.</summary>
    public CaretPosition MoveVisually(CaretPosition from, bool toRight) => _navigator.MoveVisually(from, toRight);

    /// <summary>The caret position on the edge a line starts from on screen: the left for a left-to-right paragraph, the
    /// right for a right-to-left one.</summary>
    public CaretPosition GetLineStart(int lineIndex) => _navigator.GetLineStart(lineIndex);

    /// <summary>The caret position where a line ends: before its newline or at the end of the text, on the edge its
    /// paragraph ends on; after the last character on screen when the line wraps.</summary>
    public CaretPosition GetLineEnd(int lineIndex) => _navigator.GetLineEnd(lineIndex);

    /// <summary>The characters lying on screen between two caret positions: on one line, between the two; across lines,
    /// from the upper one to its line's end, every line between, and from the lower line's start. In order of the text,
    /// one range per unbroken run of characters.</summary>
    public IReadOnlyList<(int Start, int End)> GetVisualRanges(CaretPosition anchor, CaretPosition focus) =>
        _navigator.GetVisualRanges(anchor, focus);

    private static TextRenderingParameters Parameters(Size<double> textArea, TextWrapping textWrapping,
        TextTrimming textTrimming, HorizontalTextAlignment horizontalTextAlignment,
        VerticalTextAlignment verticalTextAlignment, bool justifyLastLine)
    {
        // The lines are laid to the width as given; the area's whole units would put a stop at its very edge past it.
        var layWidth = Double.IsFinite(textArea.Width) && textArea.Width < Int32.MaxValue ? textArea.Width : Double.NaN;
        if (Double.IsNaN(textArea.Width))
        {
            textArea.Width = Int32.MaxValue;
        }

        if (Double.IsNaN(textArea.Height))
        {
            textArea.Height = Int32.MaxValue;
        }

        return new TextRenderingParameters
        {
            HorizontalTextAlignment = horizontalTextAlignment,
            VerticalTextAlignment = verticalTextAlignment,
            JustifyLastLine = justifyLastLine,
            TextWrapping = textWrapping,
            TextTrimming = textTrimming,
            TextArea = new Rectangle<int>(Vector2F.Zero.As<int>(), textArea.As<int>()),
            LayWidth = layWidth,
        };
    }

    private RectangleF[] ShapeFrame() => Shape != null && WritingMode != WritingMode.VerticalRightToLeft &&
                                         Shape.TryGetBounds(out var min, out var max)
        ? [new RectangleF((float)min.X, (float)min.Y, (float)(max.X - min.X), (float)(max.Y - min.Y))]
        : null;

    private TextLayoutOptions Snapshot() => new()
    {
        TabSize = TabSize,
        TabStops = TabStops?.ToArray() ?? [],
        Direction = Direction,
        Composition = _composition,
        DropCap = DropCap,
        Frames = Frames?.ToArray() ?? ShapeFrame(),
        Exclusions = Exclusions?.ToArray(),
        Shape = Shape,
        ExclusionShapes = ExclusionShapes?.ToArray(),
        WritingMode = WritingMode,
        Tracking = Tracking,
        Kerning = Kerning,
        BaselineGrid = BaselineGrid,
        LineHeight = LineHeight,
        LineStacking = LineStacking,
        LineSpacing = LineSpacing,
        LineBounds = LineBounds,
        MaxLines = MaxLines,
        BalanceLines = BalanceLines,
        Language = Language,
        Fallback = Fallback,
        LoadFontsInBackground = LoadFontsInBackground,
        EmitNewlineCarets = EmitNewlineCarets,
    };

    private Size<double> Lay(string text, double fontSize, TextRenderingParameters renderingParameters, TextLayoutOptions options)
    {
        // Empty text clears the previous glyphs, or a recycled row keeps drawing its old text.
        if (string.IsNullOrEmpty(text))
        {
            OversetIndex = 0;
            Publish(new LaidOutText
            {
                Text = text,
                Attributed = _attributed,
                FontSize = fontSize,
                Font = Font,
                Options = _laidOutOptions,
                RenderingParameters = RenderingParameters,
                Glyphs = _laid?.Glyphs == null ? null : [],
                DotGlyph = _composer.DotGlyph,
                HasPendingFonts = HasPendingFonts,
            });
            _quads.Clear();
            CalculatedLayoutSize = Size<double>.Zero;
            RealTextDimensions = Size<double>.Zero;
            _textUpdated = true;
            return Size<double>.Zero;
        }

        RenderingParameters = renderingParameters;
        var laid = _composer.Lay(text, _attributed, fontSize, renderingParameters, options);
        _laidOutOptions = options;
        OversetIndex = laid.OversetIndex;
        HasPendingFonts = laid.HasPendingFonts;
        RealTextDimensions = laid.RealTextDimensions ?? RealTextDimensions;
        if (laid.NoRoom)
        {
            laid = laid with { Glyphs = _laid?.Glyphs == null ? null : [] };
            _quads.Clear();
            _textUpdated = true;
        }

        // One reference write of the result: a reader sees the previous layout or this one, never a half-aligned mixture.
        Publish(laid);
        CalculatedLayoutSize = laid.Size;
        return CalculatedLayoutSize;
    }

    private void Publish(LaidOutText laid)
    {
        _laid = laid;
        _navigator = new TextNavigator(laid);
        // After the glyphs: whoever sees the new revision sees them.
        Revision++;
    }
}

class BackToFrontComparer : IComparer<FontItem>
{
    public int Compare(FontItem left, FontItem rigth)
    {
        return rigth.Depth.CompareTo(left.Depth);
    }
}

class FrontToBackComparer : IComparer<FontItem>
{
    public int Compare(FontItem left, FontItem rigth)
    {
        return left.Depth.CompareTo(rigth.Depth);
    }
}
