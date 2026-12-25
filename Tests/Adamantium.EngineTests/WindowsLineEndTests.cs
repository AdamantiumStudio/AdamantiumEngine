using System.IO;
using System.Linq;
using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>Text with the line ends of Windows, a carriage return before each line feed, is laid out as with line feeds
/// alone: the return shows no box for the letter a font lacks.</summary>
[TestFixture]
public class WindowsLineEndTests
{
    [Test]
    public void ACarriageReturn_ShowsNothing(
        [Values(HorizontalTextAlignment.Left, HorizontalTextAlignment.Right, HorizontalTextAlignment.Justify)]
        HorizontalTextAlignment alignment,
        [Values("one\ntwo\n\nthree", "one \ntwo ", "a longer line that wraps in two\nand one more")] string text)
    {
        var expected = LayOut(text, alignment);
        var actual = LayOut(text.Replace("\n", "\r\n"), alignment);

        Assert.Multiple(() =>
        {
            Assert.That(actual.LineCount, Is.EqualTo(expected.LineCount));
            Assert.That(Shown(actual), Is.EqualTo(Shown(expected)));
        });
    }

    private static TextLayout LayOut(string text, HorizontalTextAlignment alignment)
    {
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts",
            "SourceSans3-Regular.ttf"));
        var layout = new TextLayout(typeface, typeface.Fonts[0]) { Fallback = null };
        layout.ProcessText(text, 20, new Size<double>(150, double.NaN), TextWrapping.WrapByWords, TextTrimming.None,
            alignment, VerticalTextAlignment.Top);
        return layout;
    }

    private static object[] Shown(TextLayout layout) =>
        [.. layout.GetTextData().Where(glyph => glyph.Symbol is not ('\n' or (char)0x2060))
            .Select(glyph => (object)(glyph.Symbol, glyph.LineIndex, glyph.Rect))];
}
