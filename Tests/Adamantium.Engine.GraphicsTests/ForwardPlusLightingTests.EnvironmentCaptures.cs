extern alias engine;
using System;
using System.Diagnostics;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.Templates;
using Format = Adamantium.Vulkan.Core.Format;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    private const uint CaptureSide = 32;

    private static readonly Vector3F Red = new(1f, 0f, 0f);
    private static readonly Vector3F Green = new(0f, 1f, 0f);
    private static readonly Vector3F Blue = new(0f, 0f, 1f);
    private static readonly Vector3F Yellow = new(1f, 1f, 0f);
    private static readonly Vector3F Magenta = new(1f, 0f, 1f);
    private static readonly Vector3F Cyan = new(0f, 1f, 1f);
    private static readonly Vector3F White = new(1f, 1f, 1f);

    // Each face of the captured cube is laid out as a cube file's: +X, -X, +Y (up, the engine's -Y), -Y, +Z, -Z, each
    // seen from inside with the file's up; a mark on the right of the wall ahead, and one on the far side of the ceiling,
    // come out where a cube file has them.
    [Test]
    public void ACapture_TakesEachFaceTheWayItLooks()
    {
        AddRoom(Red, Green, Blue, Yellow, Magenta, Cyan);
        AddGlowingBox("Mark ahead", new WorldPosition(2.25, 0, 2.7), new Vector3F(3.5f, 8f, 0.2f), White);
        AddGlowingBox("Mark above", new WorldPosition(0, -2.7, 2.25), new Vector3F(8f, 0.2f, 3.5f), White);
        var capture = AddCapture(WorldPosition.Zero, 8f, 10f);
        RunFrames();

        Assert.Multiple(() =>
        {
            Assert.That(CapturedAt(capture, 0, 0.5f, 0.5f), Is.EqualTo(Red), "+X");
            Assert.That(CapturedAt(capture, 1, 0.5f, 0.5f), Is.EqualTo(Green), "-X");
            Assert.That(CapturedAt(capture, 2, 0.5f, 0.5f), Is.EqualTo(Blue), "+Y, up");
            Assert.That(CapturedAt(capture, 3, 0.5f, 0.5f), Is.EqualTo(Yellow), "-Y, down");
            Assert.That(CapturedAt(capture, 4, 0.15f, 0.5f), Is.EqualTo(Magenta), "+Z, its left");
            Assert.That(CapturedAt(capture, 4, 0.85f, 0.5f), Is.EqualTo(White), "+Z, its right: the mark");
            Assert.That(CapturedAt(capture, 5, 0.5f, 0.5f), Is.EqualTo(Cyan), "-Z");
            Assert.That(CapturedAt(capture, 2, 0.5f, 0.15f), Is.EqualTo(Blue), "up, its near side");
            Assert.That(CapturedAt(capture, 2, 0.5f, 0.85f), Is.EqualTo(White), "up, its far side: the mark");
        });
    }

    // A mirror inside a red room's capture - taken two meters above it, not from inside it - reflects the room; with the
    // capture off, or with the mirror outside its box, it reflects the dark environment of a scene without a skybox.
    [Test]
    public void AMirrorInsideTheBox_ReflectsTheRoom_OutsideItTheEnvironment()
    {
        AddRoom(Red, Red, Red, Red, Red, Red);
        var capture = AddCapture(new WorldPosition(0, -2, 0), 8f, 10f);
        var mirror = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Mirror"));
        mirror.AddComponent(new Material
        {
            Lighting = LightingModel.PBR, DiffuseColor = Vector4F.One, MetallicFactor = 1f, RoughnessFactor = 0f
        });
        _universe.EntityWorld.EntityManager.AddEntity(mirror, _universe.EntityWorld.MainScene);
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -1, -2.5);
        eye.SetFreeLookAt(WorldPosition.Zero);

        var inside = MirrorRed("forward-plus-capture-mirror-inside.png");
        capture.Size = new Vector3F(0.2f, 0.2f, 0.2f);
        var outside = MirrorRed("forward-plus-capture-mirror-outside.png");
        capture.Size = new Vector3F(8f, 8f, 8f);
        capture.IsEnabled = false;
        var off = MirrorRed("forward-plus-capture-mirror-off.png");

        Assert.Multiple(() =>
        {
            Assert.That(inside, Is.GreaterThan(150), "inside the box: the room");
            Assert.That(outside, Is.LessThan(inside - 100), "outside the box");
            Assert.That(off, Is.LessThan(inside - 100), "the capture off");
        });
    }

    // What lies farther from the capture than its range is not taken: the skybox - none here, so black - shows instead.
    [TestCase(2f, false)]
    [TestCase(5f, true)]
    public void ACapture_TakesWhatIsWithinItsRange(float range, bool seen)
    {
        AddRoom(Red, Red, Red, Red, Red, Red);
        var capture = AddCapture(WorldPosition.Zero, 8f, range);
        RunFrames();

        Assert.That(CapturedAt(capture, 4, 0.5f, 0.5f), seen ? Is.EqualTo(Red) : Is.Not.EqualTo(Red));
    }

    // A capture is taken once, not every frame: again when it is asked for, when its entity moves, and when its range
    // or resolution change. How long a frame with a capture takes beside one without is written out.
    [Test]
    public void ACapture_IsTakenAgainOnlyWhenAskedMovedOrChanged()
    {
        AddRoom(Red, Green, Blue, Yellow, Magenta, Cyan);
        var capture = AddCapture(WorldPosition.Zero, 8f, 10f);
        RunFrames();
        Assert.That(capture.CapturedValue, Is.EqualTo(1UL), "taken once");
        var plain = TimeFrame();
        Assert.That(capture.CapturedValue, Is.EqualTo(1UL), "not every frame");

        capture.Capture();
        var taking = TimeFrame();
        Assert.That(capture.CapturedValue, Is.EqualTo(2UL), "asked for");
        capture.Owner.Transform.Position = new WorldPosition(0.5, 0, 0);
        RunFrames();
        Assert.That(capture.CapturedValue, Is.EqualTo(3UL), "moved");
        capture.Range = 8f;
        RunFrames();
        Assert.That(capture.CapturedValue, Is.EqualTo(4UL), "its range changed");
        capture.Resolution = 64;
        RunFrames();
        Assert.That(capture.Reflection.Width, Is.EqualTo(64u), "its resolution changed: its cubes made anew");
        Assert.That(capture.CapturedValue, Is.EqualTo(5UL), "and taken into them");
        TestContext.Out.WriteLine($"A frame: {plain:F2} ms; with a {CaptureSide}-pixel capture taken: {taking:F2} ms");
    }

    // Taken again, a capture draws into new cubes - a view on another queue may still read the old ones - which are let
    // go of; its entity taken out of the scene, it lets go of the cubes it has.
    [Test]
    public void ACaptureTakenAgainOrTakenOut_LetsGoOfItsCubes()
    {
        AddRoom(Red, Green, Blue, Yellow, Magenta, Cyan);
        var capture = AddCapture(WorldPosition.Zero, 8f, 10f);
        RunFrames();
        var first = capture.Reflection;
        capture.Capture();
        RunFrames();
        Assert.That(capture.Reflection, Is.Not.SameAs(first), "taken again into new cubes");
        RunFrames();
        Assert.That(first.IsDisposed, Is.True, "the old ones let go of");

        var taken = capture.Reflection;
        _universe.EntityWorld.EntityManager.RemoveEntity(capture.Owner);
        RunFrames();
        RunFrames();
        Assert.Multiple(() =>
        {
            Assert.That(capture.Reflection, Is.Null, "taken out of the scene");
            Assert.That(taken.IsDisposed, Is.True, "its cubes let go of");
        });
    }

    // An editor shows a selected capture's box, as it shows a selected collider: its edges over the scene, nothing while
    // it is not selected - in a high dynamic range frame as in a plain one, its lines opaque in the scene's light.
    [TestCase(false)]
    [TestCase(true)]
    public void ASelectedCapture_ShowsItsBox(bool highDynamicRange)
    {
        _processor.ShowsSelectedColliders = true;
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = highDynamicRange;
        var capture = AddCapture(WorldPosition.Zero, 2f, 10f);
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -5);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var edge = new WorldPosition(1, 0, -1);

        var unselected = BrightestNear(edge, $"forward-plus-capture-frame-unselected-{highDynamicRange}.png");
        capture.Owner.IsSelected = true;
        var selected = BrightestNear(edge, $"forward-plus-capture-frame-selected-{highDynamicRange}.png");

        Assert.Multiple(() =>
        {
            Assert.That(selected, Is.GreaterThan(100), "selected: its box's edge");
            Assert.That(unselected, Is.LessThan(30), "not selected: nothing");
        });
    }

    // The brightest pixel within one of where a point falls, the frames run.
    private int BrightestNear(WorldPosition point, string savedAs)
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), savedAs);
        var centre = PixelStart(_output.Camera, point) / 4;
        var brightest = 0;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        {
            var at = Math.Clamp(centre + dy * (int)Size + dx, 0, (int)(Size * Size) - 1) * 4;
            brightest = Math.Max(brightest, (pixels[at] + pixels[at + 1] + pixels[at + 2]) / 3);
        }

        return brightest;
    }

    // Six walls round the origin, three meters off, each glowing its color: +X, -X, -Y (up), +Y, +Z, -Z.
    private void AddRoom(Vector3F east, Vector3F west, Vector3F up, Vector3F down, Vector3F ahead, Vector3F behind)
    {
        AddGlowingBox("East", new WorldPosition(3, 0, 0), new Vector3F(0.2f, 8f, 8f), east);
        AddGlowingBox("West", new WorldPosition(-3, 0, 0), new Vector3F(0.2f, 8f, 8f), west);
        AddGlowingBox("Ceiling", new WorldPosition(0, -3, 0), new Vector3F(8f, 0.2f, 8f), up);
        AddGlowingBox("Floor", new WorldPosition(0, 3, 0), new Vector3F(8f, 0.2f, 8f), down);
        AddGlowingBox("Ahead", new WorldPosition(0, 0, 3), new Vector3F(8f, 8f, 0.2f), ahead);
        AddGlowingBox("Behind", new WorldPosition(0, 0, -3), new Vector3F(8f, 8f, 0.2f), behind);
    }

    private void AddGlowingBox(string name, WorldPosition at, Vector3F size, Vector3F glow)
    {
        var box = new ShapeTemplate(new CubeShape()).Build(new Entity(null, name));
        box.Transform.Position = at;
        box.Transform.SetBaseScale(size);
        box.AddComponent(new Material { Lighting = LightingModel.PBR, Emission = new Vector4F(glow, 0f) });
        _universe.EntityWorld.EntityManager.AddEntity(box, _universe.EntityWorld.MainScene);
    }

    private EnvironmentCapture AddCapture(WorldPosition at, float size, float range)
    {
        var entity = new Entity(null, "Capture");
        entity.Transform.Position = at;
        var capture = new EnvironmentCapture { Size = new Vector3F(size), Range = range, Resolution = CaptureSide };
        entity.AddComponent(capture);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return capture;
    }

    private void RunFrames()
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        _output.ReadFrame();
    }

    // How long one frame takes to be drawn and read back, in milliseconds.
    private double TimeFrame()
    {
        var watch = Stopwatch.StartNew();
        RunFrame();
        _output.ReadFrame();
        return watch.Elapsed.TotalMilliseconds;
    }

    // How red the mirror's face toward the camera comes out, the frames run.
    private int MirrorRed(string savedAs)
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), savedAs);
        return pixels[PixelStart(_output.Camera, new WorldPosition(0, -0.1, -0.5))];
    }

    // The color the captured cube holds at a place on a face, 0 to 1 across and down it: each channel taken as lit (over
    // a half) or dark, so a glowing wall reads as its own color.
    private static Vector3F CapturedAt(EnvironmentCapture capture, uint face, float across, float down)
    {
        using var image = Image.New2D(CaptureSide, CaptureSide, 1, Format.R16G16B16A16_SFLOAT);
        capture.Snapshot.CopyTo(image, face, 0);
        var x = Math.Clamp((int)(across * CaptureSide), 0, (int)CaptureSide - 1);
        var y = Math.Clamp((int)(down * CaptureSide), 0, (int)CaptureSide - 1);
        var texel = new byte[8];
        System.Runtime.InteropServices.Marshal.Copy(image.DataPointer + (y * (int)CaptureSide + x) * 8, texel, 0, 8);
        float Lit(int channel) => (float)BitConverter.ToHalf(texel, channel * 2) > 0.5f ? 1f : 0f;
        return new Vector3F(Lit(0), Lit(1), Lit(2));
    }
}
