using System.Linq;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Tools;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A tool dragging what a third-person camera follows - the camera rides on it - and a drag cut off.</summary>
[TestFixture]
public class ThirdPersonDragTests
{
    private TestUniverse universe;
    private TestOutput output;
    private Camera camera;
    private Selection selection;
    private TransformService transforms;
    private ToolsService tools;
    private Entity target;

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        selection = universe.EntityWorld.MainScene.Selection;
        universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));

        output = new TestOutput();
        universe.Add(output);
        var cameraEntity = new CameraTemplate().BuildEntity(null, "Camera", WorldPosition.Zero, Vector3<double>.ForwardLH, -Vector3<double>.Up,
            800, 600, 0.1f, 1000f);
        camera = cameraEntity.GetComponent<Camera>();
        output.Camera = camera;
        universe.EntityWorld.EntityManager.AddEntity(cameraEntity);

        target = new Entity(null, "Target");
        target.Transform.Position = new WorldPosition(0, 0, 10);
        target.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 2.0, 2.0, 2.0) });
        var collider = new BoxCollider();
        target.AddComponent(collider);
        collider.Initialize();
        universe.EntityWorld.EntityManager.AddEntity(target);

        transforms = new TransformService(universe.EntityWorld);
        transforms.Initialize();
        tools = new ToolsService(universe.EntityWorld);
        tools.Initialize();
        Frame();
    }

    [Test]
    public void DraggingWhatTheCameraFollows_StopsWhereThePointerStops()
    {
        camera.HostChangeTime = 0;
        universe.EntityWorld.EntityManager.SetOwner(camera.Owner, target);
        camera.SetThirdPersonCamera(target, Vector3F.Zero, CameraType.ThirdPersonFree);
        selection.Current = target;
        tools.Tool = new MoveTool();
        Frame();
        var start = target.Transform.Position;

        // The move arrow along X, which runs to the left of the pivot as this camera looks.
        var grab = PixelOf(target.Transform.Pivot) + new Vector2F(-60, 0);
        output.Pointer = grab;
        Frame();
        output.Button(MouseButton.Left, InputType.Down);
        Frame();

        output.Pointer = grab + new Vector2F(-40, 0);
        Frame();
        var moved = target.Transform.Position;
        for (int i = 0; i < 5; i++)
        {
            Frame();
        }

        Assert.That((moved - start).Length(), Is.GreaterThan(0.1), "the drag moves the target");
        Assert.That((target.Transform.Position - moved).Length(), Is.LessThan(1e-4),
            "the pointer stood still, and so does the target");
    }

    // Another tool put in use while a drag holds the target: the drag ends there, and what it changed is told.
    [Test]
    public void AnotherToolInTheMiddleOfADrag_TellsWhatTheDragChanged()
    {
        selection.Current = target;
        tools.Tool = new MoveTool();
        Frame();
        EntityEdit told = null;
        tools.Edited += (_, args) => told = args.Edit;

        var grab = PixelOf(target.Transform.Pivot);
        output.Pointer = grab;
        Frame();
        output.Button(MouseButton.Left, InputType.Down);
        Frame();
        output.Pointer = grab + new Vector2F(-40, 0);
        Frame();
        tools.Tool = new SelectTool();

        Assert.That(Frame, Throws.Nothing);
        Assert.That(told?.Entities.Single().Entity, Is.EqualTo(target), "the drag so far, a step to undo");
    }

    // The camera looked through, selected, stands its handles in its own eye: they are left out of its view, and a press
    // in it takes none of them.
    [TestCase(CameraProjectionType.Perspective)]
    [TestCase(CameraProjectionType.Ortho)]
    public void TheCameraLookedThrough_TakesNoHandlesOfItsOwn(CameraProjectionType projection)
    {
        camera.ProjectionTransitionTime = 0;
        camera.ProjectionType = projection;
        selection.Current = camera.Owner;
        tools.Tool = new RotationTool();
        Frame();
        var turn = camera.Owner.Transform.Rotation;

        var middle = new Vector2F(camera.Width / 2f, camera.Height / 2f);
        foreach (var at in new[] { middle, middle + new Vector2F(30, 10), middle + new Vector2F(-80, 40) })
        {
            output.Pointer = at;
            Frame();
            output.Button(MouseButton.Left, InputType.Down);
            Frame();
            output.Pointer = at + new Vector2F(60, 25);
            Frame();
            output.Button(MouseButton.Left, InputType.Up);
            Frame();
        }

        Assert.That(camera.Owner.Transform.Rotation, Is.EqualTo(turn), "the camera was turned by a handle of its own");
    }

    private void Frame()
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        output.Frame();
        camera.Update(new AppTime { FrameTime = 1.0 / 60 });
        transforms.Update(new AppTime());
        tools.Update(new AppTime());
    }

    private Vector2F PixelOf(WorldPosition world)
    {
        var inRender = world.OffsetFrom(camera.WorldPosition);
        var pixel = Vector3F.Project(inRender, 0, 0, camera.Width, camera.Height, 0, 1, camera.ViewMatrix * camera.ProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }
}
