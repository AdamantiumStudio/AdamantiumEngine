using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Fonts;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

[TestFixture]
public class FontAtlasStoreTests
{
    [TearDown]
    public void ReleaseDevices()
    {
        FontAtlasStore.SynchronousFill = false;
        FontAtlasStore.Reset();
        GpuFixture.ReleaseRenderDevices();
    }

    private static TextLayout Layout(string file, string text)
    {
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts", file));
        var layout = new TextLayout(typeface, typeface.Fonts[0]);
        layout.ProcessText(text, 20, new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap, TextTrimming.None,
            HorizontalTextAlignment.Left, VerticalTextAlignment.Top);
        return layout;
    }

    [Test]
    public void AnAtlasGrows_AsItsGlyphsFillIt()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var layout = Layout("SourceSans3-Regular.ttf", "a");
        var atlas = layout.EnsureAtlas(device);
        var font = layout.Font;
        var glyphs = font.Typeface.Glyphs
            .Where(g => !g.IsEmpty && g.BoundingRectangle.Width > 0 && g.BoundingRectangle.Height > 0)
            .Take(600)
            .Select(g => (font, g))
            .ToList();

        atlas.RequestAsync(glyphs);

        Assert.That(atlas.LayerCount, Is.GreaterThan(FontAtlas.InitialLayerCount), "600 glyphs need more than two layers");
        Assert.That(atlas.LayerCapacity, Is.GreaterThanOrEqualTo(atlas.LayerCount));
        Assert.That(glyphs.All(p => atlas.GetGlyphData(p.font, p.g) != null), "every glyph has its cell");
    }

    // A letter's edge is sampled past its cell, and the memory of a texture given back, white here, may be the next's.
    [Test]
    public void WhereNoGlyphLies_TheAtlasIsEmpty()
    {
        var device = GpuFixture.CreateRenderDevice();
        LeaveWhiteMemory();
        FontAtlasStore.SynchronousFill = true;
        var layout = Layout("SourceSans3-Regular.ttf", "a");
        var atlas = layout.EnsureAtlas(device);
        var glyph = layout.GetTextData().Single();

        atlas.RequestAsync([(glyph.Font, glyph.Glyph)]);

        var cell = atlas.GetGlyphData(glyph.Font, glyph.Glyph);
        using var image = atlas.Atlas.ToImage();
        var stride = image.Description.Width * 4;
        var row = new byte[stride];
        for (var y = 0; y < image.Description.Height; y++)
        {
            Marshal.Copy(image.DataPointer + (nint)(y * stride), row, 0, row.Length);
            var from = y < cell.FullGlyphSize.Height ? (int)cell.FullGlyphSize.Width * 4 : 0;
            Assert.That(row.AsSpan(from).IndexOfAnyExcept((byte)0), Is.EqualTo(-1), $"row {y}");
        }
    }

    private static void LeaveWhiteMemory()
    {
        const uint size = 1024;
        var device = GpuFixture.Main.ResourceLoaderDevice;
        var white = new byte[size * size * 4];
        Array.Fill(white, byte.MaxValue);
        using (var texture = Texture.New(device, new TextureDescription
        {
            Width = size,
            Height = size,
            Depth = 1,
            ArrayLayers = FontAtlas.InitialLayerCount,
            MipLevels = 1,
            Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM,
            InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead,
            ImageAspect = TextureAspects.Color,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource,
            Dimension = TextureDimension.Texture2D
        }))
        {
            device.UpdateTextureRegions(texture, Enumerable.Range(0, (int)FontAtlas.InitialLayerCount)
                .Select(layer => new TextureRegionUpdate((uint)layer, 0, 0, 0, size, size, white)).ToList());
            GpuFixture.Main.DeviceWaitIdle();
        }

        GpuFixture.Main.DeviceWaitIdle();
    }

    // The atlas holds every font: two typefaces bring glyphs of the same indices, which the probe would take for one
    // glyph moved - so with it off, as it is by default, nothing is reported.
    [Test]
    public void TheGlyphProbe_IsOffByDefault_AndReportsNothing()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var regular = Layout("SourceSans3-Regular.ttf", "a");
        var bold = Layout("SourceSans3-Bold.ttf", "a");
        var atlas = regular.EnsureAtlas(device);
        var before = GlyphIntegrityProbe.Findings.Count;
        IFont[] fonts = [regular.Font, bold.Font];
        var requested = fonts.SelectMany(font => font.Typeface.Glyphs
                .Where(g => !g.IsEmpty && g.BoundingRectangle.Width > 0 && g.BoundingRectangle.Height > 0)
                .Take(40)
                .Select(g => (font, g)))
            .ToList();

        atlas.RequestAsync(requested);

        Assert.Multiple(() =>
        {
            Assert.That(GlyphIntegrityProbe.IsEnabled, Is.False);
            Assert.That(requested.All(p => atlas.GetGlyphData(p.font, p.g) != null), "both fonts' glyphs are in");
            Assert.That(GlyphIntegrityProbe.Findings, Has.Count.EqualTo(before));
        });
    }

    // An off-screen render fills inline; a window's thread asking meanwhile fills inline too, into the same atlas.
    [Test]
    public void ThreadsFillingInlineAtOnce_EachGlyphGetsACellOfItsOwn()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var layout = Layout("SourceSans3-Regular.ttf", "a");
        var atlas = layout.EnsureAtlas(device);
        var font = layout.Font;
        var glyphs = font.Typeface.Glyphs
            .Where(g => !g.IsEmpty && g.BoundingRectangle.Width > 0 && g.BoundingRectangle.Height > 0)
            .Take(300)
            .Select(g => (font, g))
            .ToList();
        using var start = new System.Threading.Barrier(4);
        var threads = Enumerable.Range(0, 4).Select(t => new System.Threading.Thread(() =>
        {
            start.SignalAndWait();
            atlas.RequestAsync(glyphs.Where((_, i) => i % 4 == t || i % 3 == t).ToList());
        })).ToList();

        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());

        var cells = glyphs.Select(p => atlas.GetGlyphData(p.font, p.g)).ToList();
        Assert.That(cells, Has.None.Null, "every glyph has its cell");
        Assert.That(cells.Select(cell => (cell.DepthLayer, cell.BoundingRect)).Distinct().Count(), Is.EqualTo(cells.Count),
            "and no two share one");
    }

    // The first window to draw text asks for the atlas every window shares, and it may close before the others - a splash
    // window does, every start.
    [Test]
    public void TheAtlas_OutlivesTheDeviceThatAskedForItFirst()
    {
        var first = GpuFixture.CreateRenderDevice();
        var second = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var early = Layout("SourceSans3-Regular.ttf", "a");
        early.Update(first);
        var atlas = early.FontAtlas;

        GpuFixture.ReleaseRenderDevice(first);
        var late = Layout("SourceSans3-Regular.ttf", "b");
        late.Update(second);
        var b = late.GetTextData().Single();

        Assert.Multiple(() =>
        {
            Assert.That(atlas.GraphicsDevice, Is.SameAs(GpuFixture.Main.ResourceLoaderDevice), "made on what the application keeps");
            Assert.That(atlas.IsDisposed, Is.False);
            Assert.That(late.FontAtlas, Is.SameAs(atlas), "still the one every window shares");
            Assert.That(atlas.GetGlyphData(b.Font, b.Glyph), Is.Not.Null, "and letters still land in it");
        });
    }

    [Test]
    public void TwoFonts_ShareOneAtlas_AndKeepTheirGlyphsApart()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var regular = Layout("SourceSans3-Regular.ttf", "a");
        var bold = Layout("SourceSans3-Bold.ttf", "a");
        regular.Update(device);
        bold.Update(device);

        var regularA = regular.GetTextData().Single();
        var boldA = bold.GetTextData().Single();
        var atlas = regular.FontAtlas;
        var regularCell = atlas.GetGlyphData(regularA.Font, regularA.Glyph);
        var boldCell = atlas.GetGlyphData(boldA.Font, boldA.Glyph);

        Assert.That(bold.FontAtlas, Is.SameAs(atlas), "one atlas for every font");
        Assert.That(boldA.Glyph.Index, Is.EqualTo(regularA.Glyph.Index), "the same index in both fonts");
        Assert.That(regularCell, Is.Not.Null);
        Assert.That(boldCell, Is.Not.Null);
        Assert.That(boldCell, Is.Not.SameAs(regularCell), "a glyph of one font never draws the other's picture");
    }

    [Test]
    public void ABlockOfMoreThan4096Glyphs_DrawsThemAll()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var layout = Layout("SourceSans3-Regular.ttf", new string('a', 5000));

        layout.Update(device);

        Assert.That(layout.ElementsCount, Is.EqualTo(5000), "no glyph past a fixed cap is dropped");
    }

    // A weight animation's frame lays the text out at its own weight and draws each glyph from the two key instances
    // around it: they go into the atlas, the frame's own glyphs never do.
    [Test]
    public void AGlyphOnTheWayBetweenTwoWeights_IsDrawnFromBothKeyInstances()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts",
            "RobotoFlex-Variable.ttf"));
        var moving = typeface.Fonts[0].GetInstance([new FontVariation("wght", 400)], [new FontVariation("wght", 700)], 0.42f);
        var layout = new TextLayout(moving.Typeface, moving);
        layout.ProcessText("m", 40, new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap, TextTrimming.None,
            HorizontalTextAlignment.Left, VerticalTextAlignment.Top);

        layout.Update(device);
        var run = layout.SnapshotGlyphs();
        var word = layout.GetTextData().Single();
        var blend = word.Font.Blend;
        var atlas = layout.FontAtlas;
        var item = run.Glyphs[0];

        Assert.That(run.Count, Is.EqualTo(1));
        Assert.That(blend, Is.Not.Null, "at the text's optical size, still on the way");
        Assert.Multiple(() =>
        {
            Assert.That(atlas.GetGlyphData(blend.From, blend.From.GetGlyphByIndex(word.Glyph.Index)), Is.Not.Null);
            Assert.That(atlas.GetGlyphData(blend.To, blend.To.GetGlyphByIndex(word.Glyph.Index)), Is.Not.Null);
            Assert.That(atlas.GetGlyphData(word.Font, word.Glyph), Is.Null, "the frame's own glyph");
            Assert.That(item.SecondSource.Z, Is.GreaterThan(0), "the second key's cell");
            Assert.That(item.Second.Y, Is.EqualTo(blend.Amount).Within(1e-6));
            Assert.That(item.Source.Z, Is.GreaterThan(0));
        });
    }

    [Test]
    public void AColorGlyph_DrawsOneQuadThatRunsItsPaintProgram()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts",
            "test_glyphs-glyf_colr_1.ttf"));
        var font = typeface.Fonts[0];
        var codepoints = font.Unicodes
            .Where(u => font.TryGetGlyphIndex((int)u, out var g) &&
                        font.GetColorPaint(g).Count(o => o.Kind == ColorPaintOperationKind.PushClip) > 1)
            .Take(2)
            .ToArray();
        var layout = new TextLayout(typeface, font);
        layout.ProcessText(string.Concat(codepoints.Select(c => char.ConvertFromUtf32((int)c))), 20,
            new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap, TextTrimming.None, HorizontalTextAlignment.Left,
            VerticalTextAlignment.Top);

        layout.Update(device);
        var run = layout.SnapshotGlyphs();

        Assert.That(run.Count, Is.EqualTo(2), "a quad per color glyph, however many outlines it clips to");
        Assert.That(run.Glyphs.Take(run.Count).All(g => g.Paint.X >= 1), "each quad names its paint program");
        Assert.That(run.Glyphs[0].Paint.X, Is.Not.EqualTo(run.Glyphs[1].Paint.X), "each glyph has a program of its own");
    }

    [Test]
    public void AColorGlyph_InAnotherPalette_RunsAProgramOfItsOwn()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var typeface = Typeface.LoadFont(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fonts",
            "test_glyphs-glyf_colr_1.ttf"));
        var text = char.ConvertFromUtf32(0xF0100);

        float Program(int palette)
        {
            var layout = new TextLayout(typeface, typeface.Fonts[0]);
            layout.ProcessText(new AttributedText(text, new TextAttributes { ColorPalette = palette }), 20,
                new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap, TextTrimming.None, HorizontalTextAlignment.Left,
                VerticalTextAlignment.Top);
            layout.Update(device);
            return layout.SnapshotGlyphs().Glyphs[0].Paint.X;
        }

        Assert.That(Program(1), Is.Not.EqualTo(Program(0)), "the palette's colors are a program of their own");
        Assert.That(Program(1), Is.EqualTo(Program(1)), "and the same palette asks for the same program");
    }

    [Test]
    public void AColorGlyphOfLayers_DrawsAQuadPerLayerInItsPaletteColor()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var layout = Layout("chromacheck-colr.ttf", "\U0000E900");
        var font = layout.Font;
        font.TryGetGlyphIndex(0xE900, out var glyph);
        var layers = font.GetColorLayers(glyph);

        layout.Update(device);
        var run = layout.SnapshotGlyphs();

        Assert.That(layers, Is.Not.Empty, "the glyph has 'COLR' version 0 layers");
        Assert.That(run.Count, Is.EqualTo(layers.Count), "a quad per layer");
        for (var i = 0; i < layers.Count; i++)
        {
            Assert.That(run.Glyphs[i].Paint.X, Is.Zero, "a layer is an ordinary glyph, not a paint program");
            Assert.That(run.Glyphs[i].Color, Is.EqualTo(layers[i].Color.Value.ToVector4()), "in the palette's color");
        }
    }

    [Test]
    public void AGlyphFromAnImage_DrawsOneQuadThatRunsItsProgram()
    {
        var device = GpuFixture.CreateRenderDevice();
        FontAtlasStore.SynchronousFill = true;
        var layout = Layout("NotoColorEmoji.subset.ttf", "\U00002049\U00002049");

        layout.Update(device);
        var run = layout.SnapshotGlyphs();

        Assert.That(run.Count, Is.EqualTo(2), "a quad per glyph");
        Assert.That(run.Glyphs[0].Paint.X, Is.GreaterThanOrEqualTo(1), "the quad names the program that samples the image");
        Assert.That(run.Glyphs[1].Paint.X, Is.EqualTo(run.Glyphs[0].Paint.X), "the image is in the atlas once");
        Assert.That(layout.FontAtlas.HasPendingGlyphs, Is.False, "the image has landed");
    }
}
