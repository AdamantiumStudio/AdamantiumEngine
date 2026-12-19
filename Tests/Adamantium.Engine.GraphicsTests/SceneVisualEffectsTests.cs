extern alias engine;
using System;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene's volumetric fires and lightning drawn by the Forward+ pass, seen flat, two meters across the frame;
/// the world's up, -Y, is the frame's top.</summary>
[TestFixture]
public class SceneVisualEffectsTests
{
    private const uint Size = 256;
    private const int Red = 0;
    private const int Blue = 2;
    // In pixels a meter.
    private const float Scale = Size / 2f;
    // A meter below the center: a fire two meters tall standing there fills the frame from its foot to its tips.
    private static readonly WorldPosition FireStandsAt = new(0, 1, 0);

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
        var environment = _universe.EntityWorld.MainScene.Environment;
        environment.BackgroundColor = Vector3F.Zero;
        environment.HighDynamicRange = true;
        environment.Glow = SceneEnvironment.DefaultGlow;
        LookFrom(new WorldPosition(0, 0, -6));
        _output.Camera.ShowProjectionAtOnce(CameraProjectionType.Ortho, new Vector2F(Scale, Scale));
    }

    [TearDown]
    public void ShutDown()
    {
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    // A fire fades out before its box's faces, so it is never cut flat by them: by its sides, its top and its foot,
    // nothing lights in any frame for a second.
    [Test]
    public void AVolumetricFire_FadesOutBeforeItsBoxFaces()
    {
        Add(new VolumetricFire { Size = new Vector3F(1, 2, 1) }, FireStandsAt);

        var pixels = DrawBrightest(TimeSpan.FromSeconds(1), "scene-volumetric-fire-faces.png");

        var left = (uint)(Size / 2 - 0.49f * Scale);
        var right = (uint)(Size / 2 + 0.49f * Scale);
        var brightestAtFaces = 0f;
        for (var y = Row(0.98f); y <= Row(-0.98f); y++)
        {
            brightestAtFaces = Math.Max(brightestAtFaces, Math.Max(Brightness(pixels, left, y), Brightness(pixels, right, y)));
        }

        for (var x = left; x <= right; x++)
        {
            brightestAtFaces = Math.Max(brightestAtFaces,
                Math.Max(Brightness(pixels, x, Row(0.98f)), Brightness(pixels, x, Row(-0.98f))));
        }

        Assert.That(brightestAtFaces, Is.LessThan(0.02f));
    }

    // A fire two meters tall about the center: wide, bright and warm low down, narrower and dimmer high up.
    [Test]
    public void AVolumetricFire_BurnsWideAndHotAtItsBaseNarrowingAbove()
    {
        Add(new VolumetricFire(), FireStandsAt);

        var pixels = Draw(TimeSpan.FromSeconds(0.5), "scene-volumetric-fire.png");

        var low = Row(-0.6f);
        var high = Row(0.6f);
        Assert.Multiple(() =>
        {
            Assert.That(LitWidth(pixels, low), Is.GreaterThan(LitWidth(pixels, high)), "wider low than high");
            Assert.That(Channel(pixels, Size / 2, low, Red), Is.GreaterThan(Channel(pixels, Size / 2, low, Blue) + 60),
                "warm low down");
            Assert.That(Brightness(pixels, 4, Size / 2), Is.LessThan(0.05f), "nothing far to its side");
        });
    }

    // The same fire seen from its side, a quarter turn about it: a volume, it burns there too.
    [Test]
    public void AVolumetricFire_BurnsSeenFromItsSide()
    {
        LookFrom(new WorldPosition(6, 0, 0));
        Add(new VolumetricFire(), FireStandsAt);

        var pixels = Draw(TimeSpan.FromSeconds(0.5), "scene-volumetric-fire-side.png");

        Assert.That(LitWidth(pixels, Row(-0.6f)), Is.GreaterThan(Size / 8));
    }

    // Drawn a little later, the flame has moved: it lives.
    [Test]
    public void AVolumetricFire_MovesAsTimeGoesOn()
    {
        Add(new VolumetricFire(), FireStandsAt);

        var before = Draw(TimeSpan.FromSeconds(0.4), "scene-volumetric-fire-before.png");
        var after = Draw(TimeSpan.FromSeconds(0.4), "scene-volumetric-fire-after.png");

        var changed = 0;
        for (var i = 0; i < before.Length; i += 4)
        {
            if (Math.Abs(before[i] - after[i]) > 24)
            {
                changed++;
            }
        }

        Assert.That(changed, Is.GreaterThan(200));
    }

    // Lightning from a meter above the center to a meter below it, striking again and again: its channel lights nearly
    // every row between, its brightest seen over a second, and nothing far to its side.
    [Test]
    public void Lightning_LightsAChannelFromItsEntityToItsTarget()
    {
        Add(new Lightning { Target = new Vector3F(0, 2, 0), Interval = 0.3f, Branching = 0 },
            new WorldPosition(0, -1, 0));

        var pixels = DrawBrightest(TimeSpan.FromSeconds(1), "scene-lightning.png");

        var lit = 0;
        var rows = 0;
        for (var y = Row(0.8f); y <= Row(-0.8f); y++)
        {
            rows++;
            if (LitWidth(pixels, y) > 0)
            {
                lit++;
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(lit, Is.GreaterThan(rows * 9 / 10), "the channel runs the whole way");
            Assert.That(Brightness(pixels, 4, Size / 2), Is.LessThan(0.05f), "nothing far to its side");
        });
    }

    private void LookFrom(WorldPosition eye)
    {
        _output.Camera.Owner.Transform.Position = eye;
        _output.Camera.SetFreeLookAt(WorldPosition.Zero);
    }

    private void Add(Component component, WorldPosition position = default)
    {
        var entity = new Entity(null, component.GetType().Name);
        entity.Transform.Position = position;
        entity.AddComponent(component);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
    }

    // The row of the frame at a height in meters above the center: the world's up is -Y, the frame's top.
    private static uint Row(float height) => (uint)(Size / 2 - height * Scale);

    // The universe keeps time by its own clock: the effects live as long as the frames are drawn for.
    private byte[] Draw(TimeSpan lasting, string savedAs)
    {
        var drawing = System.Diagnostics.Stopwatch.StartNew();
        while (drawing.Elapsed < lasting)
        {
            RunFrame();
        }

        return Save(_output.ReadFrame(), savedAs);
    }

    // Every frame drawn for that long, each pixel the brightest it was in any of them: a flash is caught whenever it fell.
    private byte[] DrawBrightest(TimeSpan lasting, string savedAs)
    {
        var drawing = System.Diagnostics.Stopwatch.StartNew();
        byte[] brightest = [];
        Image last = null;
        while (drawing.Elapsed < lasting)
        {
            RunFrame();
            last = _output.ReadFrame();
            var pixels = Pixels(last);
            if (brightest.Length == 0)
            {
                brightest = pixels;
                continue;
            }

            for (var i = 0; i < pixels.Length; i++)
            {
                brightest[i] = Math.Max(brightest[i], pixels[i]);
            }
        }

        Save(last, savedAs);
        return brightest;
    }

    private static byte[] Save(Image picture, string savedAs)
    {
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }

    private static byte[] Pixels(Image picture)
    {
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }

    // The input service updates the editor's cameras; this universe has none.
    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }

    private static int LitWidth(byte[] pixels, uint y)
    {
        var lit = 0;
        for (uint x = 0; x < Size; x++)
        {
            if (Brightness(pixels, x, y) > 0.3f)
            {
                lit++;
            }
        }

        return lit;
    }

    private static float Brightness(byte[] pixels, uint x, uint y) =>
        (Channel(pixels, x, y, Red) + Channel(pixels, x, y, 1) + Channel(pixels, x, y, Blue)) / (3 * 255f);

    private static int Channel(byte[] pixels, uint x, uint y, int channel) => pixels[(int)((y * Size + x) * 4) + channel];
}
