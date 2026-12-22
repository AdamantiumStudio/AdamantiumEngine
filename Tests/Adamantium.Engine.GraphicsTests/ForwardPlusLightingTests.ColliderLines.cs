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

    // A model's collider on its root, its mesh on a part under it, as an imported car's: what the part hides of the
    // collider is drawn dimmed through it, as through a mesh of the collider's own entity.
    [Test]
    public void TheHiddenLinesOfAModelsCollider_AreDrawnThroughItsParts()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(-3, -6, -9);
        eye.SetFreeLookAt(new WorldPosition(4, 0, 4));
        _processor.ShowsSelectedColliders = true;

        var onItsOwnMesh = GreenOf(colliderOnRoot: false, "forward-plus-collider-on-its-mesh.png");
        var onTheModelsRoot = GreenOf(colliderOnRoot: true, "forward-plus-collider-on-a-models-root.png");

        Assert.That(onTheModelsRoot, Is.EqualTo(onItsOwnMesh).Within(5).Percent,
            $"collider lines drawn: {onTheModelsRoot} on the model's root, {onItsOwnMesh} on its own mesh");
    }

    // What a derived processor knows an entity for, with no collider on it, is drawn as a collider is, in the color it
    // gives: with every collider shown, with its entity selected, and not otherwise.
    [Test]
    public void AShapeWithoutACollider_IsDrawnWhenACollidersWouldBe_InItsOwnColor()
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(-3, -6, -9);
        eye.SetFreeLookAt(new WorldPosition(4, 0, 4));
        var scene = _universe.EntityWorld.MainScene;
        var model = new Entity(null, "Model");
        model.Transform.Position = new WorldPosition(4, 0, 4);
        _rendering.DetachProcessor(_processor);
        _processor = new OutliningSceneProcessor(model, new Vector3F(4, 3, 4), new Vector3F(0.1f, 0.2f, 1f));
        _rendering.AttachProcessor(_processor);
        _universe.EntityWorld.EntityManager.AddEntity(model, scene);

        var hidden = BlueNow("forward-plus-shape-hidden.png");
        _processor.ShowColliders = true;
        var shown = BlueNow("forward-plus-shape-shown.png");
        _processor.ShowColliders = false;
        _processor.ShowsSelectedColliders = true;
        var notSelected = BlueNow("forward-plus-shape-not-selected.png");
        scene.Selection.Select([model]);
        var selected = BlueNow("forward-plus-shape-selected.png");

        TestContext.Out.WriteLine($"blue pixels: {hidden}, {shown}, {notSelected}, {selected}");
        Assert.Multiple(() =>
        {
            Assert.That(hidden, Is.Zero);
            Assert.That(shown, Is.GreaterThan(100), "every collider shown");
            Assert.That(notSelected, Is.Zero);
            Assert.That(selected, Is.EqualTo(shown).Within(2).Percent);
        });
    }

    private int BlueNow(string savedAs)
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), savedAs);
        var blue = 0;
        for (var pixel = 0; pixel < pixels.Length; pixel += 4)
        {
            if (pixels[pixel + 2] > pixels[pixel] + 60 && pixels[pixel + 2] > pixels[pixel + 1] + 30)
            {
                blue++;
            }
        }

        return blue;
    }

    // The pixels of a selected blue box its collider's lines are drawn over, the collider on the box's root or on the box.
    private int GreenOf(bool colliderOnRoot, string savedAs)
    {
        var scene = _universe.EntityWorld.MainScene;
        var model = new Entity(null, "Model");
        model.Transform.Position = new WorldPosition(4, 0, 4);
        // A bare mesh, as a model's part is: a shape template would give the part a collider of its own.
        var body = new Entity(model, "Body");
        body.AddComponent(new MeshData { Mesh = new CubeShape { Size = new Vector3<double>(4, 3, 4) }.Build() });
        body.AddComponent(new Material { DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(0.1f, 0.1f, 0.7f, 0) });
        (colliderOnRoot ? model : body).AddComponent(new BoxCollider { Size = new Vector3F(4, 3, 4) });
        _universe.EntityWorld.EntityManager.AddEntity(model, scene);
        RunFrame();
        scene.Selection.Select([colliderOnRoot ? model : body]);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), savedAs);
        var green = 0;
        for (var pixel = 0; pixel < pixels.Length; pixel += 4)
        {
            if (pixels[pixel + 1] > pixels[pixel] + 20 && pixels[pixel + 1] > 40)
            {
                green++;
            }
        }

        scene.Selection.Select([]);
        _universe.EntityWorld.EntityManager.RemoveEntity(model);
        RunFrame();
        return green;
    }
}
