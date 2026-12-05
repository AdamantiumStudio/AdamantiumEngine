using System;
using System.IO;
using System.Linq;
using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The width the widest line needs: laid out again to it, whatever the alignment, the lines break where they
/// did and every letter stays inside.</summary>
[TestFixture]
public class TextLayoutLongestLineTests
{
    private const string Sentence = "The quick brown fox jumps over the lazy dog and runs on into the trees beyond the river";

    private static TextLayout Layout(object text, double width, HorizontalTextAlignment alignment,
        string font = "SourceSans3-Regular.ttf", TextDirection direction = TextDirection.Auto, Action<TextLayout> set = null)
    {
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts", font));
        var layout = new TextLayout(typeface, typeface.Fonts[0]) { Fallback = null, Direction = direction };
        set?.Invoke(layout);
        var area = new Size<double>(width, double.NaN);
        if (text is AttributedText attributed)
        {
            layout.ProcessText(attributed, 20, area, TextWrapping.WrapByWords, TextTrimming.None, alignment,
                VerticalTextAlignment.Top);
        }
        else
        {
            layout.ProcessText((string)text, 20, area, TextWrapping.WrapByWords, TextTrimming.None, alignment,
                VerticalTextAlignment.Top);
        }

        return layout;
    }

    private static int[] LineStarts(TextLayout layout) =>
        Enumerable.Range(0, layout.LineCount).Select(line => layout.GetLine(line).Start).ToArray();

    private static void AssertLaidAgainAlike(object text, double width, HorizontalTextAlignment alignment,
        string font = "SourceSans3-Regular.ttf", TextDirection direction = TextDirection.Auto, Action<TextLayout> set = null)
    {
        var first = Layout(text, width, alignment, font, direction, set);
        var longest = first.LongestLineWidth;
        var again = Layout(text, longest, alignment, font, direction, set);
        Assert.Multiple(() =>
        {
            Assert.That(longest, Is.GreaterThan(0).And.LessThanOrEqualTo(width));
            Assert.That(LineStarts(again), Is.EqualTo(LineStarts(first)), "its lines break where they did");
            // Upright text without slant: a glyph's ink is its rectangle.
            foreach (var glyph in again.GetTextData().Where(glyph => !char.IsWhiteSpace(glyph.Symbol)))
            {
                Assert.That(glyph.Rect.Left, Is.GreaterThan(-0.01), $"'{glyph.Symbol}' drawn inside");
                Assert.That(glyph.Rect.Right, Is.LessThan(longest + 0.01), $"'{glyph.Symbol}' drawn inside");
            }
        });
    }

    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Center)]
    [TestCase(HorizontalTextAlignment.Right)]
    public void AShortLine_NeedsItsOwnWidthWhateverTheAlignment(HorizontalTextAlignment alignment)
    {
        var natural = Layout("Second & last", double.NaN, HorizontalTextAlignment.Left).GetLine(0).Width;
        var layout = Layout("Second & last", 800, alignment);

        Assert.That(layout.LongestLineWidth, Is.EqualTo(natural).Within(1));
        AssertLaidAgainAlike("Second & last\nline two", 800, alignment);
    }

    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Center)]
    [TestCase(HorizontalTextAlignment.Right)]
    [TestCase(HorizontalTextAlignment.Justify)]
    public void WrappedLines_BreakWhereTheyDidLaidToIt(HorizontalTextAlignment alignment)
    {
        var layout = Layout(Sentence, 300, alignment);

        Assert.That(layout.LineCount, Is.GreaterThan(2));
        Assert.That(layout.LongestLineWidth, Is.LessThanOrEqualTo(300).And.GreaterThan(200));
        AssertLaidAgainAlike(Sentence, 300, alignment);
    }

    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Center)]
    [TestCase(HorizontalTextAlignment.Right)]
    public void AFirstLineIndent_IsPartOfItsLine(HorizontalTextAlignment alignment)
    {
        var plain = Layout("Indented words", 800, HorizontalTextAlignment.Left).LongestLineWidth;
        var text = new AttributedText("Indented words", null)
            .SetParagraph(0, 14, new ParagraphAttributes { TextIndent = 40, MarginRight = 10 });

        Assert.That(Layout(text, 800, alignment).LongestLineWidth, Is.EqualTo(plain + 50).Within(0.5));
        AssertLaidAgainAlike(text, 800, alignment);
    }

    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Center)]
    [TestCase(HorizontalTextAlignment.Right)]
    public void RightToLeftLines_NeedTheirOwnWidth(HorizontalTextAlignment alignment)
    {
        const string hebrew = "שלום עולם\nשלום";
        var text = new AttributedText(hebrew, null)
            .SetParagraph(0, hebrew.Length, new ParagraphAttributes { TextIndent = 30 });

        Assert.That(Layout(text, 800, alignment, "NotoSansHebrew-Regular.ttf", TextDirection.RightToLeft).LongestLineWidth,
            Is.LessThan(200));
        AssertLaidAgainAlike(text, 800, alignment, "NotoSansHebrew-Regular.ttf", TextDirection.RightToLeft);
    }

    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Right)]
    public void MixedDirections_NeedTheWholeLine(HorizontalTextAlignment alignment)
    {
        const string mixed = "abc שלום def\nשלום abc";

        AssertLaidAgainAlike(mixed, 800, alignment, "NotoSansHebrew-Regular.ttf");
    }

    // Wrapped at its spaces, a right-to-left line ends in a blank that its order puts at its left: not counted.
    [TestCase(HorizontalTextAlignment.Left)]
    [TestCase(HorizontalTextAlignment.Center)]
    public void WrappedRightToLeftLines_LeaveOutTheBlankTheyEndIn(HorizontalTextAlignment alignment)
    {
        const string hebrew = "שלום עולם שלום עולם שלום עולם שלום עולם שלום עולם";
        const string font = "NotoSansHebrew-Regular.ttf";
        var rightToLeft = Layout(hebrew, 150, alignment, font, TextDirection.RightToLeft);
        var widest = Enumerable.Range(0, rightToLeft.LineCount).Max(line =>
        {
            var metrics = rightToLeft.GetLine(line);
            return Layout(hebrew[metrics.Start..metrics.End].TrimEnd(), double.NaN, alignment, font,
                TextDirection.RightToLeft).LongestLineWidth;
        });

        Assert.That(rightToLeft.LineCount, Is.GreaterThan(2));
        Assert.That(rightToLeft.LongestLineWidth, Is.EqualTo(widest).Within(0.5));
        AssertLaidAgainAlike(hebrew, 150, alignment, font, TextDirection.RightToLeft);
    }

    [Test]
    public void BlanksBeforeANewline_AreNotCountedWithItsCaret()
    {
        var plain = Layout("word", 800, HorizontalTextAlignment.Left).LongestLineWidth;
        var layout = Layout("word     \nx", 800, HorizontalTextAlignment.Left, set: set => set.EmitNewlineCarets = true);

        Assert.That(layout.LongestLineWidth, Is.EqualTo(plain).Within(1e-6));
    }

    [Test]
    public void LinesComposedAParagraphAtATime_KeepTheWidthLaidTo()
    {
        Assert.That(Layout(Sentence, 300, HorizontalTextAlignment.Left,
                set: set => set.LineBreaking = LineBreaking.Paragraph).LongestLineWidth,
            Is.EqualTo(300).Within(1e-6));
    }

    // Laid again to its words' width, a drop cap could lose the room it needs beside it.
    [TestCase("Ok")]
    [TestCase("A")]
    public void TextWithADropCap_KeepsTheWidthLaidTo(string text)
    {
        Assert.That(Layout(text, 300, HorizontalTextAlignment.Left, set: set => set.DropCap = new DropCap(2))
            .LongestLineWidth, Is.EqualTo(300).Within(1e-6));
    }

    [Test]
    public void AWordWiderThanTheArea_NeedsNoMoreThanTheArea()
    {
        Assert.That(Layout("Supercalifragilisticexpialidocious", 60, HorizontalTextAlignment.Left).LongestLineWidth,
            Is.EqualTo(60).Within(1e-6));
    }

    [Test]
    public void TextInFrames_HasNoLongestLine()
    {
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts",
            "SourceSans3-Regular.ttf"));
        var layout = new TextLayout(typeface, typeface.Fonts[0]) { Frames = [new RectangleF(0, 0, 200, 400)] };
        layout.ProcessText("Framed words", 20, new Size<double>(200, 400), TextWrapping.WrapByWords, TextTrimming.None,
            HorizontalTextAlignment.Left, VerticalTextAlignment.Top);

        Assert.That(layout.LongestLineWidth, Is.Zero);
    }

    [Test]
    public void EmptyText_HasNoLongestLine()
    {
        Assert.That(Layout("", 300, HorizontalTextAlignment.Center).LongestLineWidth, Is.Zero);
    }
}
