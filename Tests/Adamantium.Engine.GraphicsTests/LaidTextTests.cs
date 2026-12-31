using System.IO;
using System.Linq;
using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

// A frame is recorded on one thread and drawn on another: the text it recorded is drawn as it was laid out then, though
// the layout has been laid out again for the next frame meanwhile.
[TestFixture]
public class LaidTextTests
{
    private const string Words = "one two three four five six seven eight nine ten";

    [TearDown]
    public void ReleaseDevices()
    {
        FontAtlasStore.SynchronousFill = false;
        FontAtlasStore.Reset();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void ATextLaidOutAgain_IsDrawnAsItWasRecorded()
    {
        var fonts = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts");
        var typeface = Typeface.LoadFont(Path.Combine(fonts, "SourceSans3-Regular.ttf"));
        var layout = new TextLayout(typeface, typeface.Fonts[0]) { Fallback = null };
        Lay(layout, 120);
        var recorded = layout.Laid;
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var narrow = Reach(layout.BuildGlyphRun(device, null));
        Assume.That(narrow, Is.LessThan(120), "the text wraps in the narrow room");

        Lay(layout, 2000);
        Assume.That(Reach(layout.BuildGlyphRun(device, null)), Is.GreaterThan(240), "and runs on in the wide one");

        Assert.That(Reach(layout.BuildGlyphRun(device, null, recorded)), Is.EqualTo(narrow));
    }

    private static void Lay(TextLayout layout, double width) =>
        layout.ProcessText(Words, 20, new Size<double>(width, double.NaN), TextWrapping.WrapByWords, TextTrimming.None,
            HorizontalTextAlignment.Left, VerticalTextAlignment.Top);

    private static float Reach(FrozenGlyphRun run) => run.Glyphs.Take(run.Count).Max(glyph => glyph.ArrangeRect.X);
}
