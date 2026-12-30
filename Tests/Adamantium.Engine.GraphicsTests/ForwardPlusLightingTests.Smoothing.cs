extern alias engine;
using System;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Rendering;
using engine::Adamantium.Engine.Templates;

namespace Adamantium.Engine.GraphicsTests;

// The edges of a high dynamic range scene, smoothed in each way there is.
public partial class ForwardPlusLightingTests
{
    // Enough for the frames before to be gathered.
    private const int GatheredFrames = 40;
    private const int Ribs = 112;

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
    [TestCase(false)]
    [TestCase(true)]
    public void WhatMoves_LeavesNoTrail(bool byTheCamera)
    {
        var bar = ShowWhiteBar(Quaternion<double>.Identity);
        var moved = byTheCamera ? _output.Camera.Owner : bar;
        Draw(AntiAliasing.Temporal);
        for (var frame = 0; frame < 20; frame++)
        {
            moved.Transform.Position += new Vector3<double>(0.03, 0, 0);
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"smoothing-moved-{byTheCamera}.png");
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

    private static int CountGrays(byte[] pixels) =>
        Enumerable.Range(0, pixels.Length / 4).Count(pixel => pixels[pixel * 4 + 1] is > 30 and < 200);
}
