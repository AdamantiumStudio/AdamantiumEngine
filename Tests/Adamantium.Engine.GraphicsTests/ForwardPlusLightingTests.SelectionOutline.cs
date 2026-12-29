extern alias engine;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Templates;
using engine::Adamantium.Engine.Tools;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A group selected: what is under it is outlined, each entity as its outline says - one it leaves out has no band
    // round it, though the group it is in is selected, and what stands under that one still has.
    [TestCase(false)]
    [TestCase(true)]
    public void WhatIsUnderASelectedGroup_IsOutlined_AsTheOutlineChooses(bool leavesOneOut)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -8);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        _universe.Satellites.Add(new engine::Adamantium.Engine.Observatory(_universe, _universe.EntityWorld));
        var tools =_universe.EntityWorld.CreateService<ToolsService>(_universe.EntityWorld);
        tools.AttachProcessor(leavesOneOut ? new LeavingOneOut() : new SelectionOutline());
        _rendering.AttachProcessor(new ToolsOverlayProcessor(tools));
        var group = new Entity(null, "Group");
        var outlined = new ShapeTemplate(new CubeShape()).Build(new Entity(group, "Outlined"));
        outlined.Transform.Position = new WorldPosition(-2, 0, 0);
        var leftOut = new ShapeTemplate(new CubeShape()).Build(new Entity(group, LeavingOneOut.Name));
        leftOut.Transform.Position = new WorldPosition(2, -1, 0);
        var standing = new ShapeTemplate(new CubeShape()).Build(new Entity(leftOut, "Standing"));
        standing.Transform.Position = new WorldPosition(0, 2, 0);
        _universe.EntityWorld.EntityManager.AddEntity(group, scene);
        RunFrame();
        scene.Selection.Select([group]);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-outline-leaves-out-{leavesOneOut}.png");
        var camera = _output.Camera;

        Assert.Multiple(() =>
        {
            Assert.That(OrangeAround(pixels, camera, outlined.Transform.WorldPosition), Is.GreaterThan(20),
                "round the outlined cube");
            Assert.That(OrangeAround(pixels, camera, standing.Transform.WorldPosition), Is.GreaterThan(20),
                "round the cube under the one left out");
            if (leavesOneOut)
            {
                Assert.That(OrangeAround(pixels, camera, leftOut.Transform.WorldPosition), Is.EqualTo(0),
                    "round the cube left out");
            }
            else
            {
                Assert.That(OrangeAround(pixels, camera, leftOut.Transform.WorldPosition), Is.GreaterThan(20),
                    "round the cube no outline leaves out");
            }
        });
    }

    // Two crossing cubes selected, one of them behind a wall: a band as wide as asked runs round their joint silhouette,
    // in front of the wall too, and nowhere over the cubes.
    [Test]
    public void ASelectionsOutline_IsABandRoundItsJointSilhouette_InFrontOfTheScene()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -8);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        _universe.Satellites.Add(new engine::Adamantium.Engine.Observatory(_universe, _universe.EntityWorld));
        var tools = _universe.EntityWorld.CreateService<ToolsService>(_universe.EntityWorld);
        var outline = new SelectionOutline { Pixels = 3 };
        tools.AttachProcessor(outline);
        _rendering.AttachProcessor(new ToolsOverlayProcessor(tools));
        var group = new Entity(null, "Group");
        new ShapeTemplate(new CubeShape { Size = new Vector3<double>(2, 1, 1) }).Build(new Entity(group, "Across"));
        new ShapeTemplate(new CubeShape { Size = new Vector3<double>(1, 2, 1) }).Build(new Entity(group, "Down"));
        var wall = new ShapeTemplate(new CubeShape { Size = new Vector3<double>(3, 3, 0.2) }).Build(new Entity(null, "Wall"));
        wall.Transform.Position = new WorldPosition(1.6, 0, -2);
        _universe.EntityWorld.EntityManager.AddEntity(group, scene);
        _universe.EntityWorld.EntityManager.AddEntity(wall, scene);
        RunFrame();
        scene.Selection.Select([group]);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-outline-band.png");
        var camera = _output.Camera;
        var center = PixelStart(camera, WorldPosition.Zero) / 4;
        int row = center / (int)Size, column = center % (int)Size;
        bool IsBand(int x, int y)
        {
            var pixel = (y * (int)Size + x) * 4;
            return pixels[pixel] > 200 && pixels[pixel + 1] is > 100 and < 200 && pixels[pixel + 2] < 70;
        }

        var leftward = Enumerable.Range(0, column).Where(x => IsBand(x, row)).ToArray();
        var rightward = Enumerable.Range(column, (int)Size - column).Where(x => IsBand(x, row)).ToArray();
        var all = Enumerable.Range(0, (int)(Size * Size)).Count(at => IsBand(at % (int)Size, at / (int)Size));
        TestContext.Out.WriteLine($"band left {string.Join(",", leftward)}, right {string.Join(",", rightward)} of {column}, {all} in all, {camera.PixelsPerPoint} pixels a point");
        var width = 3 * camera.PixelsPerPoint;
        Assert.Multiple(() =>
        {
            Assert.That(leftward, Has.Length.EqualTo(width).Within(1), "one band on the left, none over the cubes");
            Assert.That(rightward, Has.Length.EqualTo(width).Within(1), "one on the right, over the wall");
            Assert.That(leftward[^1] - leftward[0], Is.EqualTo(leftward.Length - 1), "whole");
            Assert.That(rightward[^1] - rightward[0], Is.EqualTo(rightward.Length - 1));
        });
    }

    // Two outlines in one frame, as of what is selected and what the pointer is over: each round its own, in its color.
    [Test]
    public void TwoOutlinesOfAFrame_AreEachRoundItsOwn()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -8);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        _universe.Satellites.Add(new engine::Adamantium.Engine.Observatory(_universe, _universe.EntityWorld));
        var tools = _universe.EntityWorld.CreateService<ToolsService>(_universe.EntityWorld);
        var one = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "One"));
        one.Transform.Position = new WorldPosition(-2, 0, 0);
        var other = new ShapeTemplate(new CubeShape()).Build(new Entity(null, "Other"));
        other.Transform.Position = new WorldPosition(2, 0, 0);
        tools.AttachProcessor(new OutlineOfOne(one, Colors.Orange.ToVector4()));
        tools.AttachProcessor(new OutlineOfOne(other, new Vector4F(0, 0, 1, 1)));
        _rendering.AttachProcessor(new ToolsOverlayProcessor(tools));
        _universe.EntityWorld.EntityManager.AddEntity(one, scene);
        _universe.EntityWorld.EntityManager.AddEntity(other, scene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-two-outlines.png");
        int blueLeft = 0, blueRight = 0;
        for (var at = 0; at < Size * Size; at++)
        {
            if (pixels[at * 4 + 2] > 200 && pixels[at * 4] < 70)
            {
                _ = at % (int)Size < Size / 2 ? blueLeft++ : blueRight++;
            }
        }

        // The view may be mirrored: whichever side the orange cube is on, the blue one is on the other.
        var isOneOnTheLeft = PixelStart(_output.Camera, one.Transform.WorldPosition) / 4 % (int)Size < Size / 2;
        Assert.Multiple(() =>
        {
            Assert.That(OrangeAround(pixels, _output.Camera, one.Transform.WorldPosition), Is.GreaterThan(20));
            Assert.That(OrangeAround(pixels, _output.Camera, other.Transform.WorldPosition), Is.EqualTo(0));
            Assert.That(isOneOnTheLeft ? blueRight : blueLeft, Is.GreaterThan(20));
            Assert.That(isOneOnTheLeft ? blueLeft : blueRight, Is.EqualTo(0));
        });
    }

    // The outline's pixels - orange - in a square round where a cube's center comes on the screen, a cube wide.
    private static int OrangeAround(byte[] pixels, Camera camera, WorldPosition center)
    {
        const int Reach = 22;
        var start = PixelStart(camera, center) / 4;
        var centerX = start % (int)Size;
        var centerY = start / (int)Size;
        var count = 0;
        for (var y = centerY - Reach; y <= centerY + Reach; y++)
        {
            for (var x = centerX - Reach; x <= centerX + Reach; x++)
            {
                if (x < 0 || y < 0 || x >= Size || y >= Size)
                {
                    continue;
                }

                var pixel = (y * (int)Size + x) * 4;
                if (pixels[pixel] > 200 && pixels[pixel + 1] is > 100 and < 200 && pixels[pixel + 2] < 70)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
