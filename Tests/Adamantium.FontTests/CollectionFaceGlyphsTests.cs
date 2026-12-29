using System.IO;
using Adamantium.Fonts;
using Adamantium.Fonts.Common;
using NUnit.Framework;

namespace Adamantium.FontTests;

/// <summary>A collection whose faces each have glyphs of their own (Apple's Helvetica.ttc): each face draws with its own
/// glyphs, not with those of the face read last; faces sharing their glyphs share one typeface.</summary>
public class CollectionFaceGlyphsTests
{
    private const string Cascadia = "TTFFonts/CascadiaCode-Regular.ttf";
    private const string Adlam = "ScriptFonts/NotoSansAdlam-Regular.ttf";

    [Test]
    public void EachFaceOfACollection_DrawsWithItsOwnGlyphs()
    {
        var cascadia = File.ReadAllBytes(Cascadia);
        var adlam = File.ReadAllBytes(Adlam);
        var collection = Typeface.LoadFont(
            SfntBuilder.Collection(SfntBuilder.TablesOf(cascadia), SfntBuilder.TablesOf(adlam)), 3);
        var alone = Typeface.LoadFont(cascadia, 3).GetFont(0);

        var first = collection.GetFont(0);
        var second = collection.GetFont(1);
        var drawn = first.GetGlyphByUnicode('A');
        var expected = alone.GetGlyphByUnicode('A');

        Assert.Multiple(() =>
        {
            Assert.That(collection.Fonts, Has.Count.EqualTo(2));
            Assert.That(drawn.Index, Is.EqualTo(expected.Index));
            Assert.That(drawn.BoundingRectangle, Is.EqualTo(expected.BoundingRectangle), "the first face's own A");
            Assert.That(first.Typeface.GlyphCount, Is.EqualTo(alone.Typeface.GlyphCount));
            Assert.That(second.Typeface, Is.Not.SameAs(first.Typeface));
        });
    }

    [Test]
    public void OneFaceOfACollection_IsReadWithoutTheOthers()
    {
        var file = SfntBuilder.Collection(SfntBuilder.TablesOf(File.ReadAllBytes(Cascadia)),
            SfntBuilder.TablesOf(File.ReadAllBytes(Adlam)));
        var whole = Typeface.LoadFont(file, 3).GetFont(1);

        var second = Typeface.LoadFont(new FontStreamReader(file), 3, [1]);

        Assert.Multiple(() =>
        {
            Assert.That(second.Fonts, Has.Count.EqualTo(1), "the other face is not read");
            Assert.That(second.GetFont(0).FontFamily, Is.EqualTo(whole.FontFamily));
            Assert.That(second.GlyphCount, Is.EqualTo(whole.Typeface.GlyphCount));
        });
    }

    [Test]
    public void FacesOfOneFile_AreEachReadOnceAndApart()
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, "OneFaceAtATime.ttc");
        File.WriteAllBytes(path, SfntBuilder.Collection(SfntBuilder.TablesOf(File.ReadAllBytes(Cascadia)),
            SfntBuilder.TablesOf(File.ReadAllBytes(Adlam))));
        var faces = FontFaceReader.Read(path);

        Assert.That(faces, Has.Count.EqualTo(2));
        Assert.That(TypefaceStore.TryGetFont(faces[1], out _), Is.False);

        var second = FontCollection.Load(faces[1]);

        Assert.Multiple(() =>
        {
            Assert.That(second.FontFamily, Is.EqualTo(faces[1].Family));
            Assert.That(FontCollection.Load(faces[1]), Is.SameAs(second));
            Assert.That(TypefaceStore.TryGetFont(faces[0], out _), Is.False, "the first face stays unread");
        });
    }

    // Noto Sans CJK: one set of glyphs for Chinese, Japanese and Korean, mapped to characters in their own ways.
    [Test]
    public void FacesOfOneFileSharingTheirGlyphs_AreReadTogether()
    {
        var faces = FontFaceReader.Read("OTFFonts/FontCollections/NotoSansCJK-Regular.ttc");

        var last = FontCollection.Load(faces[^1]);

        Assert.That(TypefaceStore.TryGetFont(faces[0], out var first), Is.True, "read with the last");
        Assert.Multiple(() =>
        {
            Assert.That(first.Typeface, Is.SameAs(last.Typeface));
            Assert.That(first.FontFamily, Does.StartWith(faces[0].Family));
            Assert.That(last.FontFamily, Does.StartWith(faces[^1].Family));
        });
    }

    [Test]
    public void AFileOfOneFont_IsTheSameTypefaceByPathAndByFace()
    {
        var face = FontFaceReader.Read(Adlam)[0];

        Assert.That(TypefaceStore.GetTypeface(face), Is.SameAs(TypefaceStore.GetTypeface(Adlam)));
    }

    [Test]
    public void FacesSharingTheirGlyphs_ShareOneTypeface()
    {
        var collection = Typeface.LoadFont("OTFFonts/FontCollections/NotoSansCJK-Regular.ttc", 3);

        Assert.That(collection.Fonts, Has.Count.GreaterThan(1));
        Assert.That(collection.Fonts, Has.All.Property(nameof(IFont.Typeface)).SameAs(collection));
    }
}
