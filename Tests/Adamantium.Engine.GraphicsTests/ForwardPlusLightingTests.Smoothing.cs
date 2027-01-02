extern alias engine;
using System;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.Graphics.Core.Models;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Rendering;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

// The edges of a high dynamic range scene, smoothed in each way there is.
public partial class ForwardPlusLightingTests
{
    // Enough for the frames before to be gathered.
    private const int GatheredFrames = 40;
    private const int Ribs = 112;
    private const int Stripes = 40;
    // By how much, of 255, a pixel stands out from those beside it to be seen as a dot.
    private const int SeenDots = 6;

    // A white bar turned a little: with one sample its edges are steps of white and black, smoothed they have grays.
    [Test]
    public void ASlantedEdge_IsSmooth_BySamplesAndByTheFramesBefore()
    {
        ShowWhiteBar(GetTurn(8));

        var off = CountGrays(Draw(AntiAliasing.Off));
        var samples = CountGrays(Draw(AntiAliasing.Multisampled));
        var frames = CountGrays(Draw(AntiAliasing.Temporal));

        Assert.Multiple(() =>
        {
            Assert.That(off, Is.LessThan(20), "one sample");
            Assert.That(samples, Is.GreaterThan(100), "the output's samples");
            Assert.That(frames, Is.GreaterThan(100), "the frames before");
        });
    }

    // A scene not of high dynamic range is smoothed by the frames before as well, and shown as bright as it was.
    [Test]
    public void ASlantedEdge_OfASceneNotOfHighDynamicRange_IsSmoothByTheFramesBefore()
    {
        ShowWhiteBar(GetTurn(8));
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = false;

        var off = Draw(AntiAliasing.Off);
        var frames = Draw(AntiAliasing.Temporal);

        Assert.Multiple(() =>
        {
            Assert.That(CountGrays(off), Is.LessThan(20), "one sample");
            Assert.That(CountGrays(frames), Is.GreaterThan(100), "the frames before");
            Assert.That(MiddleOf(frames), Is.EqualTo(MiddleOf(off)).Within(2), "the bar's own color");
            Assert.That(CountWhite(frames), Is.EqualTo(CountWhite(off)).Within(CountWhite(off) / 10), "the bar's size");
        });
    }

    // Drawn apart to be smoothed, it has the colors it has drawn straight into the output's frame.
    [Test]
    public void ASceneNotOfHighDynamicRange_SmoothedByTheFramesBefore_HasItsOwnColors()
    {
        var bar = ShowWhiteBar(GetTurn(8));
        bar.GetComponent<Material>().Emission = new Vector4F(0.2f, 0.2f, 0.2f, 0);
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = false;

        var straight = MiddleOf(Draw(AntiAliasing.Multisampled));
        var frames = MiddleOf(Draw(AntiAliasing.Temporal));

        Assert.That(straight, Is.InRange(20, 235), "the bar is neither black nor white");
        Assert.That(frames, Is.EqualTo(straight).Within(2));
    }

    // Over what is as opaque as itself: the frames before leave no rim along its edges, wider than the samples smooth.
    [Test]
    public void AnEdgeOverWhatIsOpaque_HasNoRim()
    {
        ShowWhiteBar(GetTurn(8));
        var wall = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Wall"));
        wall.AddComponent(new Material
        {
            DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(0.05f, 0.1f, 0.05f, 0)
        });
        wall.Transform.Position = new WorldPosition(0, 0, 2);
        wall.Transform.ScaleFactor = new Vector3F(20, 20, 0.1f);
        _universe.EntityWorld.EntityManager.AddEntity(wall, _universe.EntityWorld.MainScene);

        var samples = Draw(AntiAliasing.Multisampled);
        var frames = Draw(AntiAliasing.Temporal);

        var most = Enumerable.Range(0, samples.Length).Max(at => Math.Abs(samples[at] - frames[at]));
        Assert.That(most, Is.LessThan(64));
    }

    // Nothing moves: the picture gathered does not either, though each frame is drawn elsewhere in the pixels.
    [Test]
    public void AStillScene_GatheredFromItsFrames_StaysStill()
    {
        ShowWhiteBar(GetTurn(8));
        var before = Draw(AntiAliasing.Temporal);
        var most = 0;
        for (var frame = 0; frame < 8; frame++)
        {
            RunFrame();
            var now = Pixels(_output.ReadFrame(), "smoothing-still.png");
            for (var i = 0; i < now.Length; i++)
            {
                most = Math.Max(most, Math.Abs(now[i] - before[i]));
            }
        }

        Assert.That(most, Is.LessThan(24));
    }

    // Light that grows smoothly over a surface, as over a cloud: the frames gathered leave no pattern of dots on it,
    // however long it stands.
    [TestCase(1f)]
    [TestCase(0.5f)]
    public void SmoothLight_StandingLong_GrowsNoDots(float share)
    {
        _processor.SceneShare = share;
        ShowWhiteBar(Quaternion<double>.Identity).Transform.Position = new WorldPosition(0, 0, 50);
        ShowWallByALamp();
        for (var go = 0; go < 5; go++)
        {
            Draw(AntiAliasing.Temporal);
        }

        var pixels = Pixels(_output.ReadFrame(), $"smoothing-smooth-light-{share}.png");
        var most = 0;
        for (var row = (int)Size / 4; row < (int)Size * 3 / 4; row++)
        {
            for (var column = (int)Size / 4; column < (int)Size * 3 / 4; column++)
            {
                var at = (row * (int)Size + column) * 4 + 1;
                // By how much a pixel stands out from those to its left and right.
                most = Math.Max(most, Math.Abs(2 * pixels[at] - pixels[at - 4] - pixels[at + 4]));
            }
        }

        TestContext.Out.WriteLine($"{most} at most, the middle {MiddleOf(pixels)}");
        Assert.That(most, Is.LessThan(SeenDots));
    }

    // Ribs thinner than a pixel, about as far apart as pixels are: the samples of one frame meet them in whole patches,
    // of the next one elsewhere. The patches are not to flash over the surface.
    [Test]
    public void RibsThinnerThanAPixel_DoNotFlash()
    {
        ShowWhiteBar(GetTurn(3)).Transform.ScaleFactor = new Vector3F(1.6f, 1.6f, 0.1f);
        for (var i = 0; i < Ribs; i++)
        {
            var rib = new ShapeTemplate(new CubeShape()).Build(new Entity(null, $"Rib {i}"));
            rib.AddComponent(new Material { DiffuseColor = new Vector4F(0, 0, 0, 1) });
            rib.Transform.Position = new WorldPosition(0, (i - Ribs / 2) * 1.5 / Ribs, -0.1);
            rib.Transform.ScaleFactor = new Vector3F(1.5f, 0.15f * 1.5f / Ribs, 0.01f);
            rib.Transform.Rotation = GetTurn(1);
            _universe.EntityWorld.EntityManager.AddEntity(rib, _universe.EntityWorld.MainScene);
        }

        var before = Draw(AntiAliasing.Temporal);
        var most = 0;
        for (var frame = 0; frame < 8; frame++)
        {
            RunFrame();
            var now = Pixels(_output.ReadFrame(), $"smoothing-ribs-{frame}.png");
            most = Math.Max(most, Enumerable.Range(0, now.Length).Max(at => Math.Abs(now[at] - before[at])));
        }

        Assert.That(most, Is.LessThan(40));
    }

    // As when lightning flashes: what stands still is as bright as its light in the very next frame, not some later
    // one.
    [Test]
    public void LightThatChangesAtOnce_IsSeenAtOnce()
    {
        var wall = ShowWhiteBar(GetTurn(3));
        wall.Transform.ScaleFactor = new Vector3F(1.6f, 1.6f, 0.1f);
        var material = wall.GetComponent<Material>();
        material.Emission = new Vector4F(0.05f, 0.05f, 0.05f, 0);
        var dark = MiddleOf(Draw(AntiAliasing.Temporal));
        material.Emission = new Vector4F(2, 2, 2, 0);
        RunFrame();
        var flash = MiddleOf(Pixels(_output.ReadFrame(), "smoothing-flash.png"));
        var bright = MiddleOf(Draw(AntiAliasing.Temporal));

        Assert.That(flash - dark, Is.GreaterThan(0.9 * (bright - dark)));
    }

    // In a world drawn on change alone: enough frames are asked for as the view turns, and none once it rests.
    [Test]
    public void FramesToGather_AreAskedFor_WhileTheViewChanges_AndNoneAtRest()
    {
        var asking = new FramesAskedProcessor();
        _rendering.DetachProcessor(_processor);
        _processor = asking;
        _rendering.AttachProcessor(_processor);
        ShowWhiteBar(GetTurn(8));
        Draw(AntiAliasing.Temporal);

        asking.Asked = 0;
        RunFrame();
        var atRest = asking.Asked;
        _output.Camera.Owner.Transform.Position += new Vector3<double>(0.1, 0, 0);
        RunFrame();

        Assert.That((atRest, asking.Asked >= 16), Is.EqualTo((0, true)));
    }

    // Something moving by itself, or the camera going past it: it is white where it is now, and leaves no trail.
    [TestCase(false, 1f)]
    [TestCase(true, 1f)]
    [TestCase(false, 0.5f)]
    [TestCase(true, 0.5f)]
    public void WhatMoves_LeavesNoTrail(bool byTheCamera, float share)
    {
        _processor.SceneShare = share;
        var bar = ShowWhiteBar(Quaternion<double>.Identity);
        var moved = byTheCamera ? _output.Camera.Owner : bar;
        Draw(AntiAliasing.Temporal);
        for (var frame = 0; frame < 20; frame++)
        {
            moved.Transform.Position += new Vector3<double>(0.03, 0, 0);
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"smoothing-moved-{byTheCamera}-{share}.png");
        var middle = (int)Math.Round((Clip(_output.Camera, bar.Transform.WorldPosition) + 1) / 2 * Size);
        var row = Enumerable.Range(0, (int)Size).Select(x => (int)pixels[((int)Size / 2 * (int)Size + x) * 4 + 1])
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(row[middle], Is.GreaterThan(200), "where it is");
            Assert.That(row.Where((_, x) => Math.Abs(x - middle) > 14).Max(), Is.LessThan(12),
                $"beside it: {string.Join(" ", row)}");
        });
    }

    // A dark wheel over a road in the shade, uneven but for no more than a little: what comes out from behind it looks
    // at once as it does with nothing gone over it - far behind it, or almost touching it as a road does a tire.
    [TestCase(1f, 0.3)]
    [TestCase(0.5f, 0.3)]
    [TestCase(1f, 0.04)]
    [TestCase(0.5f, 0.04)]
    public void WhatADarkThingGoesOver_IsNoDarkerBehindIt(float share, double behind)
    {
        _processor.SceneShare = share;
        var bar = ShowWhiteBar(Quaternion<double>.Identity);
        bar.GetComponent<Material>().Emission = new Vector4F(0.01f, 0.01f, 0.01f, 0);
        ShowUnevenRoad(behind);
        bar.Transform.Position = new WorldPosition(-0.6, 0, 0);
        Draw(AntiAliasing.Temporal);
        for (var frame = 0; frame < 30; frame++)
        {
            bar.Transform.Position += new Vector3<double>(0.03, 0, 0);
            RunFrame();
        }

        var moving = Pixels(_output.ReadFrame(), $"smoothing-shade-{share}-{behind}.png");
        var middle = (int)Math.Round((Clip(_output.Camera, bar.Transform.WorldPosition) + 1) / 2 * Size);
        var still = Draw(AntiAliasing.Temporal);
        var darker = Enumerable.Range(middle - 70, 56).Select(x => ColumnOf(still, x) - ColumnOf(moving, x)).ToArray();

        Assert.That(darker.Max(Math.Abs), Is.LessThan(1), string.Join(" ", darker.Select(by => $"{by:F1}")));
    }

    // As a road seen from another side: its light goes down little by little all over. It is as dark as it should be at
    // each moment, not as it was some frames ago - or what comes out from behind a wheel is darker than the rest.
    [TestCase(1f, 0.02)]
    [TestCase(0.5f, 0.02)]
    [TestCase(1f, 0)]
    [TestCase(0.5f, 0)]
    public void LightThatFadesAllOver_IsNotBehind(float share, double goes)
    {
        _processor.SceneShare = share;
        ShowWhiteBar(Quaternion<double>.Identity).Transform.Position = new WorldPosition(0, 0, 50);
        var road = ShowUnevenRoad(0.3);
        Draw(AntiAliasing.Temporal);
        for (var frame = 0; frame < 25; frame++)
        {
            _output.Camera.Owner.Transform.Position += new Vector3<double>(goes, 0, 0);
            foreach (var material in road)
            {
                material.Emission *= 0.96f;
            }

            RunFrame();
        }

        var fading = Pixels(_output.ReadFrame(), $"smoothing-fading-{share}-{goes}.png");
        var still = Draw(AntiAliasing.Temporal);
        var middle = (int)Size / 2;
        var brighter = ColumnOf(fading, middle) / ColumnOf(still, middle);

        Assert.That(brighter, Is.EqualTo(1).Within(0.05));
    }

    // As a truck's shadow goes off a road with the camera after it: the road is as light at once as it is for good, or
    // each frame leaves a faint print of the shadow where it was.
    [TestCase(1f)]
    [TestCase(0.5f)]
    public void WhatAShadowGoesOff_HoldsNoPrintOfIt(float share)
    {
        _processor.SceneShare = share;
        ShowWhiteBar(Quaternion<double>.Identity).Transform.Position = new WorldPosition(0, 0, 50);
        var road = ShowUnevenRoad(0.3);
        Shade(road, 0.1f);
        Draw(AntiAliasing.Temporal);
        for (var frame = 0; frame < 4; frame++)
        {
            Shade(road, frame < 3 ? 1 : 10);
            _output.Camera.Owner.Transform.Position += new Vector3<double>(0.03, 0, 0);
            RunFrame();
        }

        var lit = Pixels(_output.ReadFrame(), $"smoothing-shadow-off-{share}.png");
        var still = Draw(AntiAliasing.Temporal);
        var middle = (int)Size / 2;

        Assert.That(ColumnOf(lit, middle) / ColumnOf(still, middle), Is.EqualTo(1).Within(0.01));
    }

    private static void Shade(Material[] road, float by)
    {
        foreach (var material in road)
        {
            material.Emission *= by;
        }
    }

    // A lamp on a wall that grows lighter: by as much more light the lamp would be past the brightest there is.
    [Test]
    public void ALampOnAWallThatGrowsLighter_DoesNotFlare()
    {
        var lamp = ShowWhiteBar(Quaternion<double>.Identity);
        lamp.Transform.ScaleFactor = new Vector3F(0.03f, 0.03f, 0.1f);
        lamp.GetComponent<Material>().Emission = new Vector4F(30, 30, 30, 0);
        _universe.EntityWorld.MainScene.Environment.Glow = 0.5f;
        var road = ShowUnevenRoad(0.3);
        Draw(AntiAliasing.Temporal);
        var most = 0;
        for (var frame = 0; frame < 12; frame++)
        {
            foreach (var material in road)
            {
                material.Emission *= 1.2f;
            }

            RunFrame();
            most = Math.Max(most, CountWhite(Pixels(_output.ReadFrame(), "smoothing-lamp.png")));
        }

        Assert.That(most, Is.LessThanOrEqualTo(CountWhite(Draw(AntiAliasing.Temporal)) + 4));
    }

    // One thing put in place of another, where that was or nearer, or where nothing was: nothing of what showed there is
    // seen through it, from its first frame on.
    [TestCase(1f, 0.3)]
    [TestCase(0.5f, 0.3)]
    [TestCase(1f, 0.1)]
    [TestCase(1f, 40)]
    public void WhatIsPutInPlaceOfAnother_ShowsNothingOfIt(float share, double behind)
    {
        _processor.SceneShare = share;
        var manager = _universe.EntityWorld.EntityManager;
        manager.RemoveEntity(ShowWhiteBar(Quaternion<double>.Identity));
        ShowStripes(behind, 2, 0.08f, 0.03f);
        Draw(AntiAliasing.Temporal);
        foreach (var stripe in _universe.EntityWorld.MainScene.RootEntities
                     .Where(each => each.Name.StartsWith("Stripe")).ToArray())
        {
            manager.RemoveEntity(stripe);
        }

        ShowStripes(0.3, 92, 0.08f, 0.03f);
        // What the world is told of now is drawn from the next frame on.
        RunFrame();
        var shown = new byte[3][];
        for (var frame = 0; frame < shown.Length; frame++)
        {
            RunFrame();
            shown[frame] = Pixels(_output.ReadFrame(), $"smoothing-replaced-{share}-{behind}-{frame}.png");
        }

        var still = Draw(AntiAliasing.Temporal);
        var off = shown.Select(each => DifferenceOf(each, still)).ToArray();
        Assert.That(off, Is.All.LessThan(share < 1 ? 2 : 1));
    }

    // Parts of a thing are in the world as soon as they hang under it, and those taken away leave with the next frame:
    // for one frame both are drawn. What was nearer in it leaves nothing on what stands behind it then.
    [TestCase(1f)]
    [TestCase(0.5f)]
    public void WhatIsPutBehindAPartTakenAway_ShowsNothingOfIt(float share)
    {
        _processor.SceneShare = share;
        var manager = _universe.EntityWorld.EntityManager;
        manager.RemoveEntity(ShowWhiteBar(Quaternion<double>.Identity));
        var road = new Entity(null, "Road");
        manager.AddEntity(road, _universe.EntityWorld.MainScene);
        ShowStripes(0.29, 2, 0.08f, 0.03f, road);
        Draw(AntiAliasing.Temporal);
        var old = road.Dependencies.ToArray();
        ShowStripes(0.3, 92, 0.08f, 0.03f, road);
        foreach (var stripe in old)
        {
            manager.RemoveEntity(stripe);
        }

        RunFrame();
        var shown = new byte[3][];
        for (var frame = 0; frame < shown.Length; frame++)
        {
            RunFrame();
            shown[frame] = Pixels(_output.ReadFrame(), $"smoothing-behind-{share}-{frame}.png");
        }

        var still = Draw(AntiAliasing.Temporal);
        var off = shown.Select(each => DifferenceOf(each, still)).ToArray();
        TestContext.Out.WriteLine(string.Join(", ", off));
        Assert.That(off, Is.All.LessThan(share < 1 ? 2 : 1));
    }

    // The frames before still fill in what stops: it does not show the few pixels of one frame.
    [Test]
    public void WhatStops_StaysSmooth()
    {
        _processor.SceneShare = 0.5f;
        var bar = ShowWhiteBar(GetTurn(8));
        Draw(AntiAliasing.Temporal);
        for (var frame = 0; frame < 20; frame++)
        {
            bar.Transform.Position += new Vector3<double>(0.002, 0, 0);
            RunFrame();
        }

        RunFrame();
        var stopped = Pixels(_output.ReadFrame(), "smoothing-stopped.png");
        RunFrame();
        var next = Pixels(_output.ReadFrame(), "smoothing-stopped-next.png");
        var still = Draw(AntiAliasing.Temporal);

        Assert.That(new[] { DifferenceOf(stopped, still), DifferenceOf(next, still) }, Is.All.LessThan(0.4));
    }

    // A road in the shade, this far behind the middle: what it is made of.
    private void ShowWallByALamp()
    {
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var lamp = new LightTemplate().BuildEntity(null, "Lamp", LightType.Point);
        lamp.Transform.Position = new WorldPosition(-1, -1, -1.5);
        lamp.GetComponent<Light>().Range = 20;
        lights.AddLight(lamp);
        var wall = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Wall"));
        wall.AddComponent(new Material { DiffuseColor = new Vector4F(0.3f, 0.3f, 0.3f, 1) });
        wall.Transform.Position = new WorldPosition(0, 0, 0.3);
        wall.Transform.ScaleFactor = new Vector3F(10, 10, 0.1f);
        _universe.EntityWorld.EntityManager.AddEntity(wall, scene);
    }

    private Material[] ShowUnevenRoad(double behind) => ShowStripes(behind, 2, 0.08f, 0.03f);

    // Stripes of two lights, turned by so many degrees.
    private Material[] ShowStripes(double behind, float turn, float lighter, float darker, Entity owner = null)
    {
        var road = new Material[Stripes];
        for (var i = 0; i < Stripes; i++)
        {
            var stripe = new ShapeTemplate(new CubeShape()).Build(new Entity(owner, $"Stripe {i}"));
            var light = i % 2 == 0 ? lighter : darker;
            var material = new Material
            {
                DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(light, light, light, 0)
            };
            stripe.AddComponent(material);
            road[i] = material;
            var (sin, cos) = Math.SinCos(double.DegreesToRadians(turn));
            var across = (i - Stripes / 2) * 5.0 / Stripes;
            stripe.Transform.Position = new WorldPosition(-across * sin, across * cos, behind);
            stripe.Transform.ScaleFactor = new Vector3F(8, 5f / Stripes, 0.1f);
            stripe.Transform.Rotation = GetTurn(turn);
            if (owner == null)
            {
                _universe.EntityWorld.EntityManager.AddEntity(stripe, _universe.EntityWorld.MainScene);
            }
        }

        return road;
    }

    // The mean of a column's pixels.
    private static double ColumnOf(byte[] pixels, int x) =>
        Enumerable.Range(0, (int)Size).Average(y => pixels[(y * (int)Size + x) * 4 + 1]);

    // Drawn with a quarter of the pixels, the frames before fill in the rest: close to what all of them show, and
    // much closer than the few of one frame.
    [Test]
    public void ASceneOfFewerPixels_IsFilledInByTheFramesBefore()
    {
        ShowWhiteBar(GetTurn(8));
        var whole = Draw(AntiAliasing.Temporal);

        _processor.SceneShare = 0.5f;
        RunFrame();
        var first = DifferenceOf(Pixels(_output.ReadFrame(), "smoothing-half-first.png"), whole);
        var gathered = DifferenceOf(Draw(AntiAliasing.Temporal), whole);

        Assert.Multiple(() =>
        {
            Assert.That(gathered, Is.LessThan(first / 2), "against one frame");
            Assert.That(gathered, Is.LessThan(1), "against all the pixels");
        });
    }

    // The frames before are what fills it in: without them the scene has all of the frame's pixels.
    [TestCase(AntiAliasing.Off)]
    [TestCase(AntiAliasing.Multisampled)]
    public void WithoutTheFramesBefore_TheSceneHasAllThePixels(AntiAliasing antiAliasing)
    {
        ShowWhiteBar(GetTurn(8));
        var whole = Draw(antiAliasing);
        _processor.SceneShare = 0.5f;

        Assert.That(Draw(antiAliasing), Is.EqualTo(whole));
    }

    // The mean difference of the pixels' numbers.
    private static double DifferenceOf(byte[] first, byte[] second) =>
        first.Zip(second, (one, other) => Math.Abs(one - other)).Average();

    private Entity ShowWhiteBar(Quaternion<double> turn)
    {
        var scene = _universe.EntityWorld.MainScene;
        scene.Environment.HighDynamicRange = true;
        scene.Environment.Glow = 0;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var bar = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Bar"));
        bar.AddComponent(new Material
        {
            DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(2, 2, 2, 0)
        });
        bar.Transform.ScaleFactor = new Vector3F(0.2f, 3, 0.1f);
        bar.Transform.Rotation = turn;
        _universe.EntityWorld.EntityManager.AddEntity(bar, scene);
        return bar;
    }

    private static Quaternion<double> GetTurn(float degrees) =>
        Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitZ, float.DegreesToRadians(degrees)).As<double>();

    private byte[] Draw(AntiAliasing antiAliasing)
    {
        _processor.AntiAliasing = antiAliasing;
        for (var frame = 0; frame < GatheredFrames; frame++)
        {
            RunFrame();
        }

        return Pixels(_output.ReadFrame(), $"smoothing-{antiAliasing}.png");
    }

    private static int MiddleOf(byte[] pixels) => pixels[((int)Size / 2 * (int)Size + (int)Size / 2) * 4 + 1];

    private static int CountWhite(byte[] pixels) =>
        Enumerable.Range(0, pixels.Length / 4).Count(pixel => pixels[pixel * 4 + 1] > 200);

    private static int CountGrays(byte[] pixels) =>
        Enumerable.Range(0, pixels.Length / 4).Count(pixel => pixels[pixel * 4 + 1] is > 30 and < 200);
}
