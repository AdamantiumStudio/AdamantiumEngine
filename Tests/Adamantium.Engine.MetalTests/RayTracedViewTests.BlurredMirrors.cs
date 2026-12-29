using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using CameraProjectionType = Adamantium.ECS.Components.CameraProjectionType;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

// What rough surfaces mirror in the usual frame, held against the view drawn by rays.
public partial class RayTracedViewTests
{
    private static WorldPosition FloorEye => new(0.4, -1.2, -4);

    [Test]
    public void ARoughFloor_MirrorsWhatStandsOnIt_Blurred([Values(0.13f, 0.25f, 0.4f)] float rough,
        [Values(CameraProjectionType.Perspective, CameraProjectionType.Ortho)] CameraProjectionType projection)
    {
        _output.Camera.ShowProjectionAtOnce(projection, new Vector2<float>(100, 100));
        MirrorByRays();
        AddGlowingOn(Metal(rough));

        AssertBlurredAlike($"blurred-floor-{rough}-{projection}", 0.1);
    }

    [Test]
    public void ARoughBall_MirrorsWhatIsRoundIt_Blurred([Values(0.2f, 0.4f)] float rough)
    {
        MirrorByRays();
        AddGlowing();
        AddBox(new Vector3<double>(3, 1.5, 0.1), new WorldPosition(1.5, 0, -7), Glowing(0.2f, 0.7f, 0.2f));
        Add(new SphereShape { Tessellation = 96 }, Metal(rough)).Transform.Position = new WorldPosition(0.9, 0, -0.8);

        // Small on the ball, the image is mostly edge.
        AssertBlurredAlike($"blurred-ball-{rough}", 0.4);
    }

    // Bumps lean the normals off the plane they are on: the pixels round one are of the same floor for all that.
    [Test]
    public void ABumpyFloor_MirrorsWhatStandsOnIt()
    {
        MirrorByRays();
        using var bumps = MakeTexture((column, row) =>
            new Color(column % 4 < 2 ? 70 : 186, row % 4 < 2 ? 70 : 186, 230, 255));
        var floor = Metal(0.25f);
        floor.NormalTexture = bumps;
        floor.NormalScale = 1;
        AddGlowingOn(floor);

        AssertBlurredAlike("blurred-bumps", 0.2);
    }

    // The red one stands before the floor far behind it: none of its light is that floor's.
    [Test]
    public void WhatIsBesideOnThePicture_GivesNoLightToTheMirror([Values(0, 0.003, 0.006)] double aside)
    {
        MirrorByRays();
        _universe.EntityWorld.MainScene.Environment.Glow = 0;
        AddBox(new Vector3<double>(20, 20, 0.1), new WorldPosition(0, 0, 12), Metal(0.2f));
        var near = AddBox(new Vector3<double>(0.8, 0.8, 0.02), new WorldPosition(aside, 0, 0), Metal(0.2f));
        AddBox(new Vector3<double>(2.2, 2.2, 0.02), new WorldPosition(0, 0, -5), Glowing(1, 0, 0));
        _processor.Display = ViewDisplay.Shaded;

        var picture = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-beside.png");
        near.Visible = false;
        var alone = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-beside-alone.png");
        // Which pixels the near one covers, in part too.
        AddBox(new Vector3<double>(0.8, 0.8, 0.02), new WorldPosition(aside, 0, 0), Glowing(0, 0, 1));
        _universe.EntityWorld.MainScene.Environment.HasTracedReflections = false;
        var covered = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-beside-covered.png");

        Assert.That((int)MeanAround(picture, 0.5, 0.5).R, Is.GreaterThan(150), "what is behind the eye");
        for (var at = 0; at < picture.Length; at += 4)
        {
            if (covered[at + 2] == 0)
            {
                Assert.That((int)picture[at], Is.LessThan(alone[at] + 5), $"pixel {at / 4 % Size}, {at / 4 / Size}");
            }
        }
    }

    // Of a lamp that few of the rays meet the mirror shows an even glow, not blots.
    [Test]
    public void ASmallBrightLamp_GivesARoughMirrorAnEvenGlow([Values(0.2f, 0.3f)] float rough)
    {
        MirrorByRays();
        AddMirrorWall(Metal(rough));
        AddBox(new Vector3<double>(0.2, 0.2, 0.05), new WorldPosition(0, 0, -7), Glowing(20, 20, 20));
        _processor.Display = ViewDisplay.Shaded;

        var picture = Draw(MirrorEye, WorldPosition.Zero, "blurred-small-lamp.png");

        var mirrored = PixelsLike(picture, color => color.R > 40, 0, 1);
        Assert.That(mirrored, Is.GreaterThan(Size * Size / 50), "mirrored at all");
        Assert.That(PixelsUneven(picture, 4, 10), Is.LessThan(Size * Size / 200));
    }

    // Bars about as wide as the pixels, with a rough mirror behind them, leave it its image, however rough they are.
    [Test]
    public void ARoughMirrorBehindAFineGrille_IsNotDark([Values(0.0147, 0.022, 0.0295)] double step)
    {
        MirrorByRays();
        AddBox(new Vector3<double>(12, 12, 0.1), new WorldPosition(0, 0, 3), Metal(0.3f));
        AddBox(new Vector3<double>(40, 40, 0.1), new WorldPosition(0, 0, -12), Glowing(0.6f, 0.6f, 0.6f));
        var material = Metal(0.3f);
        material.DiffuseColor = new Vector4F(0, 0, 0, 1);
        for (var bar = -30; bar < 30; bar++)
        {
            AddBox(new Vector3<double>(step / 2, 4, 0.004), new WorldPosition(bar * step, 0, 0), material);
        }

        _processor.Display = ViewDisplay.Shaded;
        var eye = new WorldPosition(0, 0, -4);
        var rough = LightOf(Draw(eye, WorldPosition.Zero, "blurred-grille.png"), 0.45, 0.55);
        material.RoughnessFactor = 0.05f;
        var smooth = LightOf(Draw(eye, WorldPosition.Zero, "blurred-grille-smooth.png"), 0.45, 0.55);

        Assert.That(smooth, Is.GreaterThan(1000), "mirrored at all");
        Assert.That(rough / smooth, Is.InRange(0.9, 1.1));
    }

    // At the level of sharp reflections alone a smooth floor mirrors as before, and a rough one the environment alone.
    [Test]
    public void AViewOfSharpReflections_HasNoBlurredOnes()
    {
        MirrorByRays();
        var floor = Metal(0.05f);
        AddGlowingOn(floor);
        _processor.Display = ViewDisplay.Shaded;
        var smooth = Draw(FloorEye, WorldPosition.Zero, "level-smooth-blurred.png");
        _processor.ReflectionLevel = ReflectionLevel.Sharp;
        var smoothSharp = Draw(FloorEye, WorldPosition.Zero, "level-smooth-sharp.png");
        floor.RoughnessFactor = 0.3f;
        var roughSharp = Draw(FloorEye, WorldPosition.Zero, "level-rough-sharp.png");
        _processor.ReflectionLevel = ReflectionLevel.Off;
        var roughOff = Draw(FloorEye, WorldPosition.Zero, "level-rough-off.png");

        Assert.That(PixelsApart(smoothSharp, smooth, 0), Is.Zero);
        Assert.That(PixelsApart(smoothSharp, roughSharp, 30), Is.GreaterThan(Size * Size / 50), "mirrored at all");
        Assert.That(PixelsApart(roughSharp, roughOff, 0), Is.Zero);
    }

    // Nothing is blurred in a view of smooth mirrors alone; with a rough one in it too these stay as they were.
    [Test]
    public void ASmoothMirror_StaysAsItIs_WithARoughOneInTheView([Values(0.05f, 0.1f)] float smooth)
    {
        MirrorByRays();
        _universe.EntityWorld.MainScene.Environment.Glow = 0;
        AddGlowingOn(Metal(smooth));
        // Behind the eye, for the rough one to mirror.
        AddBox(new Vector3<double>(12, 12, 0.1), new WorldPosition(0, 0, -8), Glowing(0.2f, 0.7f, 0.2f));
        _processor.Display = ViewDisplay.Shaded;
        var alone = Draw(FloorEye, WorldPosition.Zero, "smooth-alone.png");
        // Close before the eye, in the upper half of the view: none of the floor seen mirrors it.
        AddBox(new Vector3<double>(0.15, 0.15, 0.05), new WorldPosition(0.3, -1.2, -3), Metal(0.3f));
        var beside = Draw(FloorEye, WorldPosition.Zero, "smooth-beside-rough.png");

        Assert.That(PixelsApart(HalfDown(beside), HalfDown(alone), 0), Is.Zero);
        Assert.That(PixelsApart(beside, alone, 5), Is.GreaterThan(100), "the rough one is seen");
    }

    private static byte[] HalfDown(byte[] picture) => picture[(picture.Length / 2)..];

    // However bright a lamp is, it is mirrored as bright, by one pixel in full or by many a little.
    [Test]
    public void ALamp_GivesAllItsLightToABlurredMirror([Values(0.5f, 50f)] float glow,
        [Values(0.12f, 0.16f, 0.3f)] float rough)
    {
        MirrorByRays();
        _universe.EntityWorld.MainScene.Environment.Exposure = -MathF.Log2(2 * glow);
        AddMirrorWall(Metal(rough));
        AddBox(new Vector3<double>(0.5, 0.5, 0.1), new WorldPosition(0, 0, -7), Glowing(glow, glow, glow));

        _processor.Display = ViewDisplay.RayTraced;
        var traced = Draw(MirrorEye, WorldPosition.Zero, "blurred-lamp.png", ClearFrames);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(MirrorEye, WorldPosition.Zero, "blurred-lamp-usual.png");

        Assert.That(LightOf(traced), Is.GreaterThan(3), "mirrored at all");
        Assert.That(LightOf(shaded) / LightOf(traced), Is.InRange(0.8, 1.25));
    }

    // A bar about a pixel wide mirrors as much as a smooth one, wherever among the pixels it is.
    [Test]
    public void AThinRoughBar_MirrorsAsASmoothOne()
    {
        MirrorByRays();
        AddBox(new Vector3<double>(30, 30, 0.1), new WorldPosition(0, 0, -12), Glowing(0.6f, 0.6f, 0.6f));
        var material = Metal(0.05f);
        var bar = AddBox(new Vector3<double>(0.016, 6, 0.016), WorldPosition.Zero, material);
        _processor.Display = ViewDisplay.Shaded;

        for (var step = 0; step < 12; step++)
        {
            bar.Transform.Position = new WorldPosition(0.3 + step * 0.004, 0, 0);
            material.RoughnessFactor = 0.05f;
            var smooth = LightOf(Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-bar-smooth.png"));
            material.RoughnessFactor = 0.3f;
            var rough = LightOf(Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-bar.png"));

            Assert.That(smooth, Is.GreaterThan(100), "mirrored at all");
            Assert.That(rough / smooth, Is.InRange(0.8, 1.2), $"step {step}");
        }
    }

    // Rough lines a pixel wide on a smooth mirror are as bright as the rest of it.
    [Test]
    public void ThinRoughLines_AreNotDark()
    {
        MirrorByRays();
        using var lines = MakeTexture((column, _) => new Color(0, column % 4 == 1 ? 90 : 5, 255, 255));
        for (var column = -30; column < 30; column++)
        {
            var material = Metal(1);
            material.MetallicRoughnessTexture = lines;
            AddBox(new Vector3<double>(0.1, 6, 0.1), new WorldPosition(column * 0.1, 0, 1), material);
        }

        AddBox(new Vector3<double>(40, 40, 0.1), new WorldPosition(0, 0, -12), Glowing(0.6f, 0.6f, 0.6f));
        _processor.Display = ViewDisplay.Shaded;
        var picture = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-lines.png");

        Assert.That(PixelsLike(picture, color => color.R < 150, 0.3, 0.7), Is.Zero);
    }

    // What hides next to nothing of a wall far off does not make its image as sharp as that of a near one.
    [Test]
    public void AFaintPaneNearTheMirror_LeavesWhatIsFarBehindItBlurred()
    {
        MirrorByRays();
        AddMirrorWall(Metal(0.3f));
        AddBox(new Vector3<double>(4, 4, 0.1), new WorldPosition(-2, 0, -12), Glowing(0.6f, 0.6f, 0.6f));
        var pane = AddBox(new Vector3<double>(20, 20, 0.02), new WorldPosition(0, 0, 0.6), new Material
        {
            DiffuseColor = new Vector4F(0, 0, 0, 0.02f), AlphaMode = AlphaMode.Blend, Faces = MaterialFaces.Front
        });
        _processor.Display = ViewDisplay.Shaded;

        var through = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-pane.png");
        pane.Visible = false;
        var clear = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "blurred-pane-none.png");

        var mirrored = PixelsLike(clear, color => color.R > 40, 0, 1);
        Assert.That(mirrored, Is.GreaterThan(Size * Size / 10), "mirrored at all");
        Assert.That(PixelsApart(through, clear, 40), Is.LessThan(Size * Size / 100));
    }

    [Test]
    public void ARoughMirror_StaysAsItIs_FrameAfterFrame()
    {
        MirrorByRays();
        AddGlowingOn(Metal(0.3f));
        AddShadowingLight(LightType.Directional, false).Intensity = 3;
        _processor.Display = ViewDisplay.Shaded;
        var first = Draw(FloorEye, WorldPosition.Zero, "blurred-still.png");

        for (var frame = 0; frame < 100; frame++)
        {
            RunFrame();
            Assert.That(PixelsApart(ReadPicture("blurred-still-now.png"), first, 2), Is.Zero, $"frame {frame}");
        }

        _universe.EntityWorld.MainScene.Environment.HasTracedReflections = false;
        var without = Draw(FloorEye, WorldPosition.Zero, "blurred-still-off.png");
        Assert.That(PixelsApart(first, without, 30), Is.GreaterThan(Size * Size / 50), "mirrored at all");
    }

    // In a flat view the plane the eye is in is seen as well, and a depth there is 0, or as good as that.
    [Test]
    public void AMirrorInThePlaneOfTheEye_IsNotDark([Values(0, 1e-5, 5e-5, 3e-4, -1e-4)] double depth)
    {
        MirrorByRays();
        _output.Camera.ShowProjectionAtOnce(CameraProjectionType.Ortho, new Vector2<float>(100, 100));
        _output.Camera.OrthoNear = -8;
        var turn = Quaternion.CreateFromAxisAngle<double>(new Vector3<double>(0.6, 0.8, 0), 0.7);
        var ahead = Vector3.Transform(new Vector3<double>(0, 0, 1), turn);
        AddBox(new Vector3<double>(30, 30, 0.1), At(0.05), Metal(0.3f)).Transform.Rotation = turn;
        AddBox(new Vector3<double>(60, 60, 0.1), At(-20), Glowing(0.6f, 0.6f, 0.6f)).Transform.Rotation = turn;
        _processor.Display = ViewDisplay.Shaded;

        var picture = Draw(At(-depth), At(1 - depth), "blurred-plane.png");

        Assert.That(PixelsLike(picture, color => color.R < 60, 0, 1), Is.LessThan(Size * Size / 1000));

        WorldPosition At(double along) => new(12.37 + ahead.X * along, -3.21 + ahead.Y * along, 7.77 + ahead.Z * along);
    }

    // As big as a planet and as far off as one, a mirror blurs as a small one near by does.
    [Test]
    public void AMirrorOfAnySize_LooksTheSame()
    {
        MirrorByRays();
        _processor.Display = ViewDisplay.Shaded;
        var near = DrawTimes(1, "blurred-size.png");
        var far = DrawTimes(3e5, "blurred-size-far.png");

        Assert.That(PixelsLike(near, color => color.R > 40, 0, 1), Is.GreaterThan(Size * Size / 50), "mirrored at all");
        Assert.That(PixelsApart(near, far, 20), Is.LessThan(Size * Size / 100));
    }

    private byte[] DrawTimes(double size, string savedAs)
    {
        var wall = AddBox(new Vector3<double>(4, 4, 0.1) * size, new WorldPosition(0, 0, size), Metal(0.3f));
        var lamp = AddBox(new Vector3<double>(1, 1, 0.1) * size, new WorldPosition(0, 0, -7 * size), Glowing(1, 1, 1));
        var picture = Draw(new WorldPosition(0, 0, -4 * size), WorldPosition.Zero, savedAs);
        wall.Visible = false;
        lamp.Visible = false;
        return picture;
    }

    // From sharp to blurred to the environment alone with no step on the way.
    [Test]
    public void ABitRougher_LooksABitOther()
    {
        MirrorByRays();
        var floor = Metal(0.02f);
        AddGlowingOn(floor);
        _processor.Display = ViewDisplay.Shaded;
        var smooth = Draw(FloorEye, WorldPosition.Zero, "blurred-step.png");
        var last = smooth;

        for (var rough = 0.03f; rough < 0.65f; rough += 0.01f)
        {
            floor.RoughnessFactor = rough;
            var next = Draw(FloorEye, WorldPosition.Zero, "blurred-step.png");
            Assert.That(PixelsApart(next, last, 60), Is.LessThan(Size * Size / 100), $"at {rough:F2}");
            last = next;
        }

        Assert.That(PixelsApart(last, smooth, 60), Is.GreaterThan(Size * Size / 50), "mirrored at all");
    }

    private static Material Metal(float rough) => new()
    {
        DiffuseColor = Vector4F.One, Lighting = LightingModel.PBR, MetallicFactor = 1, RoughnessFactor = rough
    };

    private void AddGlowingOn(Material floor)
    {
        AddBox(new Vector3<double>(12, 0.1, 12), new WorldPosition(0, 0.55, 0), floor);
        AddGlowing();
    }

    // A wide thing and a narrow one that shine by themselves.
    private void AddGlowing()
    {
        AddBox(new Vector3<double>(1, 1, 0.4), new WorldPosition(-0.6, 0, 0.4), Glowing(0.7f, 0.25f, 0.05f));
        AddBox(new Vector3<double>(0.15, 1, 0.15), new WorldPosition(0.4, 0, 0), Glowing(0.1f, 0.3f, 0.8f));
    }

    // How much light there is in a picture, or between two shares of its width, in white pixels.
    private static double LightOf(byte[] picture, double from = 0, double to = 1)
    {
        var light = 0.0;
        for (var pixel = 0; pixel < Size * Size; pixel++)
        {
            var across = (pixel % Size + 0.5) / Size;
            light += across > from && across < to ? Math.Pow(picture[pixel * 4] / 255.0, 2.2) : 0;
        }

        return light;
    }

    // How many pixels are off by more than so much from the mean of the two as far to the left and to the right.
    private static int PixelsUneven(byte[] picture, int aside, int within)
    {
        var uneven = 0;
        for (var pixel = 0; pixel < Size * Size; pixel++)
        {
            if (pixel % Size >= aside && pixel % Size < Size - aside)
            {
                var mean = (picture[(pixel - aside) * 4] + picture[(pixel + aside) * 4]) / 2;
                uneven += Math.Abs(picture[pixel * 4] - mean) > within ? 1 : 0;
            }
        }

        return uneven;
    }

    // share: how much of what is mirrored may be off, for at an edge of the surface or in a dark place it may be.
    private void AssertBlurredAlike(string savedAs, double share)
    {
        _processor.Display = ViewDisplay.RayTraced;
        var traced = Draw(FloorEye, WorldPosition.Zero, savedAs + ".png", ClearFrames);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(FloorEye, WorldPosition.Zero, savedAs + "-usual.png");
        _universe.EntityWorld.MainScene.Environment.HasTracedReflections = false;
        var without = Draw(FloorEye, WorldPosition.Zero, savedAs + "-off.png");

        var mirrored = PixelsApart(traced, without, 40);
        var apart = PixelsApart(traced, shaded, 40);
        TestContext.Out.WriteLine($"{apart} apart, {mirrored} mirrored");
        Assert.That(mirrored, Is.GreaterThan(Size * Size / 200), "mirrored at all");
        Assert.That(apart, Is.LessThan(mirrored * share));
    }
}
