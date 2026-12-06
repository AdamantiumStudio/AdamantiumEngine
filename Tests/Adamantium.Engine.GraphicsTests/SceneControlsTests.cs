extern alias engine;
extern alias ui3d;
using System;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Fonts;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.UI.Core;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Templates;
using ui3d::Adamantium.UI3D;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Controls over entities, drawn into an output of a universe after its scene, as a game draws them: the bar of
/// a progress bar where its entity's point falls on the screen, hidden by a cube in front of it unless it is seen through
/// walls, as wide on the screen near and far.</summary>
[TestFixture]
public class SceneControlsTests
{
    private const uint Size = 256;
    // A progress bar's and an icon's own size, in pixels at 100%.
    private const float BarWidth = 112;
    private const float BarHeight = 8;
    private const float IconSide = 32;
    private const int Frames = 4;

    private Universe _universe;
    private OffscreenOutput _output;

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(_output);
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor());
        rendering.AttachProcessor(new ControlProcessor());
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -10);
        eye.SetFreeLookAt(WorldPosition.Zero);
    }

    [TearDown]
    public void ShutDown()
    {
        FontAtlasStore.SynchronousFill = false;
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void AFullBar_IsDrawnInItsFill_OverItsEntitysPoint()
    {
        var bar = AddBar(new WorldPosition(0, 0, 0));

        var pixels = Draw("scene-controls-bar.png");

        Assert.That(IsFill(pixels, BarPixel(bar)), Is.True, Describe(pixels, BarPixel(bar)));
    }

    [Test]
    public void ABar_BehindACube_IsHidden()
    {
        var bar = AddBar(new WorldPosition(0, 0, 4));
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw("scene-controls-behind.png");

        Assert.That(IsFill(pixels, BarPixel(bar)), Is.False, Describe(pixels, BarPixel(bar)));
    }

    [Test]
    public void ABar_SeenThroughWalls_IsDrawnOverTheCubeInFrontOfIt()
    {
        var bar = AddBar(new WorldPosition(0, 0, 4));
        bar.ShowsThroughWalls = true;
        AddCube(new WorldPosition(0, -0.1, 0), 3);

        var pixels = Draw("scene-controls-through.png");

        Assert.That(IsFill(pixels, BarPixel(bar)), Is.True, Describe(pixels, BarPixel(bar)));
    }

    [Test]
    public void ABar_IsAsWideOnTheScreen_NearAndFar()
    {
        var near = AddBar(new WorldPosition(-1, -2, 0));
        var far = AddBar(new WorldPosition(2, 4, 30));

        var pixels = Draw("scene-controls-near-far.png");

        var nearWidth = FillWidth(pixels, BarPixel(near));
        var farWidth = FillWidth(pixels, BarPixel(far));
        Assert.Multiple(() =>
        {
            Assert.That(nearWidth, Is.EqualTo(BarWidth).Within(1), "near");
            Assert.That(farWidth, Is.EqualTo(nearWidth).Within(1), "far, as wide as near");
        });
    }

    [Test]
    public void AText_IsDrawnOverItsEntity()
    {
        FontAtlasStore.SynchronousFill = true;
        AddText("Guard");

        var pixels = Draw("scene-controls-text.png");

        Assert.That(BrightAboveOrigin(pixels), Is.GreaterThan(20), "white glyph pixels above the entity's point");
    }

    // The atlas draws glyphs on a worker: the text shows once they are in it, without anything else changing.
    [Test]
    public void AText_ShowsOnceTheAtlasHasItsGlyphs()
    {
        AddText("Scout");

        var bright = 0;
        for (var attempt = 0; attempt < 100 && bright <= 20; attempt++)
        {
            bright = BrightAboveOrigin(Draw("scene-controls-text-later.png"));
            System.Threading.Thread.Sleep(20);
        }

        Assert.That(bright, Is.GreaterThan(20), "white glyph pixels above the entity's point");
    }

    private void AddText(string text)
    {
        var entity = new Entity(null, "Named");
        entity.Transform.Position = WorldPosition.Zero;
        entity.AddComponent(new TextBlock3D { Text = text });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
    }

    private int BrightAboveOrigin(byte[] pixels)
    {
        var anchor = AnchorPixel(WorldPosition.Zero);
        var bright = 0;
        for (var y = (int)anchor.Y - 24; y < (int)anchor.Y; y++)
        {
            for (var x = (int)anchor.X - 30; x < (int)anchor.X + 30; x++)
            {
                var at = (y * (int)Size + x) * 4;
                if (pixels[at] > 200 && pixels[at + 1] > 200 && pixels[at + 2] > 200)
                {
                    bright++;
                }
            }
        }

        return bright;
    }

    // Each control at its entity's depth, written: a nearer entity's bar covers a farther one's where they cross.
    [Test]
    public void ANearerBar_CoversAFartherOne()
    {
        var far = AddBar(new WorldPosition(0.3, 0, 20));
        far.Fill = Color.FromRgba(40, 200, 60);
        AddBar(new WorldPosition(0, 0, 0));

        var pixels = Draw("scene-controls-nearer.png");

        var anchor = AnchorPixel(WorldPosition.Zero);
        Assert.That(IsFill(pixels, new Vector2F(MathF.Round(anchor.X) + 10, MathF.Round(anchor.Y) - 4)), Is.True,
            "the near bar's red where both are");
    }

    [Test]
    public void AnIcon_IsDrawnOverItsEntity()
    {
        var entity = new Entity(null, "Marked");
        entity.Transform.Position = WorldPosition.Zero;
        using var picture = new MemoryStream(Bitmap(4, 4, 30, 200, 40));
        var icon = new IconPresenter3D
        {
            Icon = Adamantium.Graphics.Texture.Load((Adamantium.Graphics.GraphicsDevice)_output.GraphicsDevice,
                picture, new TextureLoadOptions()),
        };
        entity.AddComponent(icon);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("scene-controls-icon.png");

        var anchor = AnchorPixel(WorldPosition.Zero);
        var at = Start(new Vector2F(MathF.Round(anchor.X), MathF.Round(anchor.Y) - IconSide / 2));
        Assert.That(pixels[at + 1] > 150 && pixels[at] < 100 && pixels[at + 2] < 100, Is.True,
            $"the icon's green: {pixels[at]} {pixels[at + 1]} {pixels[at + 2]}");
        icon.Icon.Dispose();
    }

    // A BMP of one color, 32 bits a pixel.
    private static byte[] Bitmap(int width, int height, byte red, byte green, byte blue)
    {
        var size = 54 + width * height * 4;
        var bytes = new byte[size];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BitConverter.TryWriteBytes(bytes.AsSpan(2), size);
        BitConverter.TryWriteBytes(bytes.AsSpan(10), 54);
        BitConverter.TryWriteBytes(bytes.AsSpan(14), 40);
        BitConverter.TryWriteBytes(bytes.AsSpan(18), width);
        BitConverter.TryWriteBytes(bytes.AsSpan(22), height);
        BitConverter.TryWriteBytes(bytes.AsSpan(26), (short)1);
        BitConverter.TryWriteBytes(bytes.AsSpan(28), (short)32);
        for (var pixel = 54; pixel < size; pixel += 4)
        {
            bytes[pixel] = blue;
            bytes[pixel + 1] = green;
            bytes[pixel + 2] = red;
            bytes[pixel + 3] = 255;
        }

        return bytes;
    }

    // The number is drawn at the depth its background got through the sprite batch, so it is never hidden under it.
    [TestCase(0.0), TestCase(7.0), TestCase(23.0), TestCase(61.0)]
    public void ABadgesNumber_IsDrawnOverItsBackground_AtAnyDistance(double distance)
    {
        FontAtlasStore.SynchronousFill = true;
        var entity = new Entity(null, "Counted");
        var position = new WorldPosition(0, 0, distance);
        entity.Transform.Position = position;
        entity.AddComponent(new Badge3D { Count = 8 });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("scene-controls-badge.png");

        var anchor = AnchorPixel(position);
        var white = 0;
        for (var y = (int)anchor.Y - 20; y < (int)anchor.Y; y++)
        {
            for (var x = (int)anchor.X - 10; x < (int)anchor.X + 10; x++)
            {
                var at = (y * (int)Size + x) * 4;
                if (pixels[at] > 200 && pixels[at + 1] > 200 && pixels[at + 2] > 200)
                {
                    white++;
                }
            }
        }

        Assert.That(white, Is.GreaterThan(5), "white glyph pixels over the badge's red");
    }

    [Test]
    public void TheControlsOfAHiddenEntity_AreNotDrawn()
    {
        var bar = AddBar(WorldPosition.Zero);
        bar.Owner.Visible = false;

        var pixels = Draw("scene-controls-hidden.png");

        Assert.That(IsFill(pixels, BarPixel(bar)), Is.False, Describe(pixels, BarPixel(bar)));
    }

    // A control of the game's own, which the processor does not know: it measures, takes its place and draws itself.
    [Test]
    public void AControlOfItsOwn_MeasuresAndDrawsItself()
    {
        var entity = new Entity(null, "Marked");
        entity.Transform.Position = WorldPosition.Zero;
        entity.AddComponent(new Swatch());
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("scene-controls-own.png");

        var anchor = AnchorPixel(WorldPosition.Zero);
        var at = Start(new Vector2F(MathF.Round(anchor.X), MathF.Round(anchor.Y) - Swatch.Side / 2));
        Assert.That(pixels[at + 2] > 150 && pixels[at] < 100 && pixels[at + 1] < 100, Is.True,
            $"the swatch's blue: {pixels[at]} {pixels[at + 1]} {pixels[at + 2]}");
    }

    private sealed class Swatch : UIComponent3D
    {
        public const float Side = 20;

        protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context) => new(Side, Side);

        protected override void OnRender(IDrawingContext context) =>
            context.DrawRectangle(Bounds, Color.FromRgba(40, 60, 220));
    }

    // Those seen through walls are drawn first: a farther one of them does not cover a nearer bar hidden behind walls.
    [Test]
    public void AFartherBarSeenThroughWalls_DoesNotCoverANearerOne()
    {
        var far = AddBar(new WorldPosition(0.3, 0, 20));
        far.Fill = Color.FromRgba(40, 200, 60);
        far.ShowsThroughWalls = true;
        AddBar(new WorldPosition(0, 0, 0));

        var pixels = Draw("scene-controls-nearer-through.png");

        var anchor = AnchorPixel(WorldPosition.Zero);
        Assert.That(IsFill(pixels, new Vector2F(MathF.Round(anchor.X) + 10, MathF.Round(anchor.Y) - 4)), Is.True,
            "the near bar's red where both are");
    }

    // A tree in one entity: a border round a name over a bar; the bar's bottom on the entity's point, its background
    // round both, the name in the border's color, inherited.
    [Test]
    public void ATree_StandsOverItsEntity_ItsTextInTheColorItInherits()
    {
        FontAtlasStore.SynchronousFill = true;
        var entity = new Entity(null, "Plated");
        entity.Transform.Position = WorldPosition.Zero;
        var name = new TextBlock3D { Text = "Guard", HorizontalAlignment = HorizontalAlignment.Center };
        var bar = new ProgressBar3D { Value = 1 };
        var stack = new StackPanel3D { Spacing = 4 };
        stack.Children.Add(name);
        stack.Children.Add(bar);
        var plate = new Border3D
        {
            Background = Color.FromRgba(30, 60, 200),
            Padding = new Thickness(6),
            Foreground = Color.FromRgba(250, 220, 40),
            Child = stack,
        };
        entity.AddComponent(plate);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);

        var pixels = Draw("scene-controls-tree.png");

        var anchor = AnchorPixel(WorldPosition.Zero);
        var corner = Start(new Vector2F(plate.Bounds.X + 2, plate.Bounds.Y + 2));
        var yellow = 0;
        for (var y = (int)name.Bounds.Y; y < (int)name.Bounds.Bottom; y++)
        {
            for (var x = (int)name.Bounds.X; x < (int)name.Bounds.Right; x++)
            {
                var at = (y * (int)Size + x) * 4;
                if (pixels[at] > 200 && pixels[at + 1] > 170 && pixels[at + 2] < 120)
                {
                    yellow++;
                }
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(plate.Bounds.Bottom, Is.EqualTo(MathF.Round(anchor.Y)).Within(0.5f), "the plate's bottom on the point");
            Assert.That(bar.Bounds.Y, Is.GreaterThan(name.Bounds.Bottom), "the bar under the name");
            Assert.That(pixels[corner + 2] > 150 && pixels[corner] < 80, Is.True, "the border's blue in its corner");
            Assert.That(IsFill(pixels, new Vector2F(bar.Bounds.X + 10, bar.Bounds.Y + 4)), Is.True, "the bar's fill");
            Assert.That(yellow, Is.GreaterThan(10), "the name in the yellow it inherits from the border");
        });
    }

    // A measure, not a check: frame time and bytes allocated a frame with many named, barred entities.
    [Explicit, TestCase(0), TestCase(100), TestCase(1000)]
    public void Measure_FramesWithManyControls(int count)
    {
        var random = new Random(1);
        for (var index = 0; index < count; index++)
        {
            var entity = new Entity(null, "Many");
            entity.Transform.Position = new WorldPosition(random.NextDouble() * 16 - 8, random.NextDouble() * 16 - 8,
                random.NextDouble() * 30);
            var plate = new StackPanel3D { Spacing = 4 };
            plate.Children.Add(new TextBlock3D { Text = "Guard " + index });
            plate.Children.Add(new ProgressBar3D { Value = (float)random.NextDouble() });
            entity.AddComponent(plate);
            _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        }

        // The atlas draws the glyphs on a worker: the frames after they land are measured.
        for (var frame = 0; frame < 60; frame++)
        {
            RunFrame();
            System.Threading.Thread.Sleep(10);
        }

        const int Measured = 200;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var frame = 0; frame < Measured; frame++)
        {
            RunFrame();
        }

        clock.Stop();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.Progress.WriteLine(
            $"MEASURE {count}: {clock.Elapsed.TotalMilliseconds / Measured:0.000} ms a frame, {allocated / Measured} bytes a frame");
    }

    private ProgressBar3D AddBar(WorldPosition position)
    {
        var entity = new Entity(null, "Barred");
        entity.Transform.Position = position;
        var bar = new ProgressBar3D { Value = 1 };
        entity.AddComponent(bar);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return bar;
    }

    private void AddCube(WorldPosition position, float size)
    {
        var cube = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Wall"));
        cube.Transform.Position = position;
        cube.Transform.ScaleFactor = new Vector3F(size, size, size);
        cube.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(cube, _universe.EntityWorld.MainScene);
    }

    // A pixel in the middle of a bar's left half: a full bar's fill.
    private Vector2F BarPixel(ProgressBar3D bar)
    {
        var anchor = AnchorPixel(bar.Owner.Transform.Position);
        return new Vector2F(MathF.Round(anchor.X) - BarWidth / 4, MathF.Round(anchor.Y) - BarHeight / 2);
    }

    private Vector2F AnchorPixel(WorldPosition point)
    {
        var camera = _output.Camera;
        var inRender = point.OffsetFrom(camera.WorldPosition);
        var pixel = Vector3F.Project(inRender, 0, 0, Size, Size, 0, 1, camera.ViewProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }

    private static bool IsFill(byte[] pixels, Vector2F pixel)
    {
        var at = Start(pixel);
        return pixels[at] > 150 && pixels[at + 1] < 130 && pixels[at + 2] < 130;
    }

    // How many pixels of a bar's fill its row has, left and right of the one given.
    private static int FillWidth(byte[] pixels, Vector2F pixel)
    {
        var y = (int)pixel.Y;
        var width = 0;
        for (var x = 0; x < (int)Size; x++)
        {
            if (Math.Abs(x - pixel.X) < BarWidth && IsFill(pixels, new Vector2F(x, y)))
            {
                width++;
            }
        }

        return width;
    }

    private static string Describe(byte[] pixels, Vector2F pixel)
    {
        var at = Start(pixel);
        return $"pixel {pixel.X},{pixel.Y}: {pixels[at]} {pixels[at + 1]} {pixels[at + 2]}";
    }

    private static int Start(Vector2F pixel) =>
        (Math.Clamp((int)pixel.Y, 0, (int)Size - 1) * (int)Size + Math.Clamp((int)pixel.X, 0, (int)Size - 1)) * 4;

    private byte[] Draw(string savedAs)
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var picture = _output.ReadFrame();
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }

    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }
}
