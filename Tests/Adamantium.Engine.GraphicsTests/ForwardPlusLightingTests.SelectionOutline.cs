extern alias engine;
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
        var kept = new ShapeTemplate(new CubeShape()).Build(new Entity(group, "Kept"));
        kept.Transform.Position = new WorldPosition(-2, 0, 0);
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
            Assert.That(OrangeAround(pixels, camera, kept.Transform.WorldPosition), Is.GreaterThan(20),
                "round the kept cube");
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

    // The outline's pixels - orange - in a square round where a cube's centre comes on the screen, a cube wide.
    private static int OrangeAround(byte[] pixels, Camera camera, WorldPosition centre)
    {
        const int Reach = 22;
        var start = PixelStart(camera, centre) / 4;
        var centreX = start % (int)Size;
        var centreY = start / (int)Size;
        var count = 0;
        for (var y = centreY - Reach; y <= centreY + Reach; y++)
        {
            for (var x = centreX - Reach; x <= centreX + Reach; x++)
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

    // Leaves out the entity of its name: what is under it is outlined all the same.
    private sealed class LeavingOneOut : SelectionOutline
    {
        public const string Name = "Left out";

        protected override bool IsOutlined(Entity entity) => entity.Name != Name;
    }
}
