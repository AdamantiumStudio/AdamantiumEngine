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
    // A selected slab's collider: what its own mesh hides of it is drawn dimmed through that mesh, but never through a
    // box standing in front of the slab - the hidden edge behind the box used to cross it.
    [Test]
    public void TheHiddenLinesOfASelectedCollider_AreNotDrawnThroughWhatStandsInFront()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(-3, -4, -9);
        eye.SetFreeLookAt(new WorldPosition(1, 0, 2));
        var scene = _universe.EntityWorld.MainScene;
        _universe.Satellites.Add(new engine::Adamantium.Engine.Observatory(_universe, _universe.EntityWorld));
        var tools = _universe.EntityWorld.CreateService<ToolsService>(_universe.EntityWorld);
        tools.AttachProcessor(new SelectionOutline());
        _rendering.AttachProcessor(new ToolsOverlayProcessor(tools));
        _processor.ShowsSelectedColliders = true;
        var slab = new ShapeTemplate(new CubeShape { Size = new Vector3<double>(8, 0.5, 6) }).Build(new Entity(null, "Slab"));
        slab.Transform.Position = new WorldPosition(4, 0.25, 4);
        slab.AddComponent(new Material { DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(0.3f, 0.5f, 0.2f, 0) });
        slab.AddComponent(new BoxCollider { Size = new Vector3F(8, 0.5f, 6) });
        var box = new ShapeTemplate(new CubeShape { Size = new Vector3<double>(1.5, 1, 1.5) }).Build(new Entity(null, "Box"));
        box.Transform.Position = new WorldPosition(0.5, -0.5, -1);
        box.AddComponent(new Material { DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(0.8f, 0.1f, 0.1f, 0) });
        _universe.EntityWorld.EntityManager.AddEntity(slab, scene);
        _universe.EntityWorld.EntityManager.AddEntity(box, scene);
        RunFrame();
        scene.Selection.Select([slab]);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "forward-plus-collider-hidden-lines.png");
        var start = PixelStart(_output.Camera, box.Transform.WorldPosition) / 4;
        int centerX = start % (int)Size, centerY = start / (int)Size, green = 0;
        for (var y = centerY - 20; y <= centerY + 20; y++)
        {
            for (var x = centerX - 20; x <= centerX + 20; x++)
            {
                var pixel = (y * (int)Size + x) * 4;
                // The box is red and the selection's outline, which is drawn over everything, orange: only the collider's
                // lines are green.
                if (pixels[pixel + 1] > pixels[pixel])
                {
                    green++;
                }
            }
        }

        Assert.That(green, Is.EqualTo(0), "pixels of the box the collider's lines are drawn over");
    }
}
