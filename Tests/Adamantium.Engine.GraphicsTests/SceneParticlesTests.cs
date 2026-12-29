extern alias engine;
using System;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Particles;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using Image = Adamantium.Imaging.Image;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene's particle emitters drawn by the Forward+ pass, the camera six meters before the origin looking at it,
/// each frame a sixtieth of a second after the one before.</summary>
[TestFixture]
public class SceneParticlesTests
{
    private const uint Size = 256;
    private const int Red = 0;
    private const int Green = 1;
    private const int Blue = 2;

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
        _universe.EntityWorld.MainScene.Environment.BackgroundColor = Vector3F.Zero;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -6);
        eye.SetFreeLookAt(WorldPosition.Zero);
    }

    [TearDown]
    public void ShutDown()
    {
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void AnEmittersParticles_AreDrawnWhereItsEntityIs()
    {
        AddEmitter(StillWhiteDiscs());

        var pixels = Draw(TimeSpan.FromSeconds(0.2), "scene-particles.png");

        Assert.Multiple(() =>
        {
            Assert.That(Brightness(pixels, Size / 2, Size / 2), Is.GreaterThan(0.9f), "at the entity");
            Assert.That(Brightness(pixels, Size / 8, Size / 2), Is.LessThan(0.05f), "away from it");
        });
    }

    [Test]
    public void AnEmitterSwitchedOff_DrawsNothing()
    {
        var emitter = StillWhiteDiscs();
        emitter.IsEnabled = false;
        AddEmitter(emitter);

        var pixels = Draw(TimeSpan.FromSeconds(0.2), "scene-particles-off.png");

        Assert.That(Brightness(pixels, Size / 2, Size / 2), Is.LessThan(0.05f));
    }

    // A fire as the emitter is made, seen flat with its glow on, the emitter half a meter below the center: the flames
    // it sends up pass the center warm, and nothing is drawn far to its side.
    [Test]
    public void AFireAsTheEmitterIsMade_BurnsWarmAboveIt()
    {
        var environment = _universe.EntityWorld.MainScene.Environment;
        environment.HighDynamicRange = true;
        environment.Glow = SceneEnvironment.DefaultGlow;
        // In pixels a meter: two meters across the frame.
        _output.Camera.ShowProjectionAtOnce(CameraProjectionType.Ortho, new Vector2F(Size / 2f, Size / 2f));
        AddEmitter(new ParticleEmitter(), new WorldPosition(0, -0.5, 0));

        var pixels = Draw(TimeSpan.FromSeconds(1.5), "scene-particles-fire.png");

        Assert.Multiple(() =>
        {
            // Over an area: tongues of the fire pass any single pixel, and the moment caught is each run's own.
            Assert.That(AverageAtCenter(pixels, Red), Is.GreaterThan(AverageAtCenter(pixels, Blue) + 40),
                "warm at the center");
            Assert.That(Brightness(pixels, 4, Size / 2), Is.LessThan(0.05f), "nothing far to the side");
        });
    }

    // One large flame rising slowly, seen flat: its tongue is wide at its base and narrow toward its tip, above.
    [Test]
    public void AFlame_NarrowsToItsTipTheWayItMoves()
    {
        _output.Camera.ShowProjectionAtOnce(CameraProjectionType.Ortho, new Vector2F(Size / 2f, Size / 2f));
        var flame = StillWhiteDiscs();
        flame.Look = ParticleLook.Flame;
        flame.Softness = 0.2f;
        flame.Direction = Vector3F.Up;
        flame.Spread = 0;
        flame.SpeedMin = 0.01f;
        flame.SpeedMax = 0.01f;
        flame.Drag = 0;
        flame.SizeStart = flame.SizeMiddle = flame.SizeEnd = 1.6f;
        // One in the pool: the first emitted fills it, and no other is drawn over it.
        flame.Capacity = 1;
        flame.Rate = 100;
        AddEmitter(flame);

        var pixels = Draw(TimeSpan.FromSeconds(0.2), "scene-particles-flame.png");

        // A fifth of the quad above and below its middle; the frame read back has the world's up at its bottom.
        Assert.That(LitWidth(pixels, Size / 2 + 40), Is.LessThan(LitWidth(pixels, Size / 2 - 40)),
            "narrower toward its tip than its base");
    }

    [Test]
    public void AStreak_IsDrawnOutThinTheWayItMoves()
    {
        _output.Camera.ShowProjectionAtOnce(CameraProjectionType.Ortho, new Vector2F(Size / 2f, Size / 2f));
        var streak = StillWhiteDiscs();
        streak.Look = ParticleLook.Streak;
        streak.Softness = 0.2f;
        streak.Direction = Vector3F.Up;
        streak.Spread = 0;
        streak.SpeedMin = 0.01f;
        streak.SpeedMax = 0.01f;
        streak.Drag = 0;
        streak.SizeStart = streak.SizeMiddle = streak.SizeEnd = 1.6f;
        streak.Capacity = 1;
        streak.Rate = 100;
        AddEmitter(streak);

        var pixels = Draw(TimeSpan.FromSeconds(0.2), "scene-particles-streak.png");

        // Toward its head, a fifth of the quad from its middle; the frame read back has the world's up at its bottom.
        var across = LitWidth(pixels, Size / 2 + 40);
        var along = LitHeight(pixels, Size / 2);
        Assert.That(across, Is.GreaterThan(0), "drawn at its head");
        Assert.That(along, Is.GreaterThan(across * 3), "longer the way it moves than across");
    }

    private static int LitHeight(byte[] pixels, uint x)
    {
        var lit = 0;
        for (uint y = 0; y < Size; y++)
        {
            if (Brightness(pixels, x, y) > 0.3f)
            {
                lit++;
            }
        }

        return lit;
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

    private static ParticleEmitter StillWhiteDiscs() => new()
    {
        Shape = ParticleShape.Point, SpeedMin = 0, SpeedMax = 0, Gravity = Vector3F.Zero, Turbulence = 0,
        LifeMin = 100, LifeMax = 100, SizeStart = 1, SizeMiddle = 1, SizeEnd = 1, ColorStart = Vector3F.One,
        ColorMiddle = Vector3F.One, ColorEnd = Vector3F.One, OpacityStart = 1, OpacityMiddle = 1, OpacityEnd = 1,
        Softness = 0.01f
    };

    private void AddEmitter(ParticleEmitter emitter, WorldPosition position = default)
    {
        var entity = new Entity(null, "Emitter");
        entity.Transform.Position = position;
        entity.AddComponent(emitter);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
    }

    // The universe keeps time by its own clock: the particles live as long as the frames are drawn for.
    private byte[] Draw(TimeSpan lasting, string savedAs)
    {
        var drawing = System.Diagnostics.Stopwatch.StartNew();
        while (drawing.Elapsed < lasting)
        {
            RunFrame();
        }

        Image picture = _output.ReadFrame();
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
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

    private static double AverageAtCenter(byte[] pixels, int channel)
    {
        const uint half = Size / 10;
        var sum = 0L;
        for (var y = Size / 2 - half; y < Size / 2 + half; y++)
        {
            for (var x = Size / 2 - half; x < Size / 2 + half; x++)
            {
                sum += Channel(pixels, x, y, channel);
            }
        }

        return sum / (4.0 * half * half);
    }

    private static float Brightness(byte[] pixels, uint x, uint y) =>
        (Channel(pixels, x, y, Red) + Channel(pixels, x, y, Green) + Channel(pixels, x, y, Blue)) / (3 * 255f);

    private static int Channel(byte[] pixels, uint x, uint y, int channel) => pixels[(int)((y * Size + x) * 4) + channel];
}
