using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Tools;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The select tool dragging what a press lands on: an entity its icon shows, not one with a look of its own.
/// </summary>
[TestFixture]
public class SelectDragTests
{
    private TestUniverse universe;
    private TestOutput output;
    private Camera camera;
    private TransformService transforms;
    private ToolsService tools;

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));
        output = new TestOutput();
        universe.Add(output);
        var cameraEntity = new CameraTemplate().BuildEntity(null, "Camera", WorldPosition.Zero, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        camera = cameraEntity.GetComponent<Camera>();
        output.Camera = camera;
        output.OwnCamera = camera;
        universe.EntityWorld.EntityManager.AddEntity(cameraEntity);
        transforms = new TransformService(universe.EntityWorld);
        transforms.Initialize();
        tools = new ToolsService(universe.EntityWorld);
        tools.Initialize();
        tools.AttachProcessor(new EntityIcons());
        tools.Tool = new SelectTool();
    }

    [Test]
    public void AnEmptyMarkedEntity_IsDraggedByItsIcon()
    {
        var marked = new Entity(null, "Empty");
        marked.Transform.Position = new WorldPosition(0, 0, 10);
        marked.AddComponent(new Marker());
        universe.EntityWorld.EntityManager.AddEntity(marked);

        var start = marked.Transform.Position;
        Drag(marked);

        Assert.That((marked.Transform.Position - start).Length(), Is.GreaterThan(0.1), "the icon's drag moves it");
    }

    // A terrain or a water: marked, so its file keeps it, but seen by meshes under it - selected by a press, not moved.
    [Test]
    public void AMarkedEntityWithALookOfItsOwn_IsSelectedNotDragged()
    {
        var marked = new Entity(null, "Ground");
        marked.Transform.Position = new WorldPosition(0, 0, 10);
        marked.AddComponent(new Marker());
        var piece = new Entity(marked, "Piece") { IsTransient = true };
        piece.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 2.0, 2.0, 2.0) });
        var collider = new BoxCollider();
        piece.AddComponent(collider);
        collider.Initialize();
        universe.EntityWorld.EntityManager.AddEntity(marked);

        var start = marked.Transform.Position;
        Drag(marked);

        Assert.Multiple(() =>
        {
            Assert.That(universe.EntityWorld.MainScene.Selection.Current, Is.EqualTo(marked), "the press selects it");
            Assert.That((marked.Transform.Position - start).Length(), Is.LessThan(1e-6), "and moves nothing");
        });
    }

    // Let go as the pointer leaves the output, in one frame: the drag ends where it was dropped, and the next press - as
    // the pointer comes back, where the entity stood - does not take it up again.
    [Test]
    public void ADragLetGoAsThePointerLeaves_EndsWhereItWasDropped()
    {
        var marked = new Entity(null, "Empty");
        marked.Transform.Position = new WorldPosition(0, 0, 10);
        marked.AddComponent(new Marker());
        universe.EntityWorld.EntityManager.AddEntity(marked);

        Frame();
        var grab = PixelOf(marked.Transform.Position);
        output.Pointer = grab;
        Frame();
        output.Button(MouseButton.Left, InputType.Down);
        Frame();
        for (var step = 1; step <= 4; step++)
        {
            output.Pointer = grab + new Vector2F(-15 * step, 0);
            Frame();
        }

        output.Button(MouseButton.Left, InputType.Up);
        output.PointerOver = false;
        Frame();
        var dropped = marked.Transform.Position;

        output.PointerOver = true;
        output.Pointer = grab;
        output.Button(MouseButton.Left, InputType.Down);
        Frame();
        output.Pointer = grab + new Vector2F(0, 15);
        Frame();
        output.Button(MouseButton.Left, InputType.Up);
        Frame();

        Assert.That((marked.Transform.Position - dropped).Length(), Is.LessThan(1e-6));
    }

    private void Drag(Entity entity)
    {
        Frame();
        var grab = PixelOf(entity.Transform.Position);
        output.Pointer = grab;
        Frame();
        output.Button(MouseButton.Left, InputType.Down);
        Frame();
        for (var step = 1; step <= 4; step++)
        {
            output.Pointer = grab + new Vector2F(-15 * step, 0);
            Frame();
        }

        output.Button(MouseButton.Left, InputType.Up);
        Frame();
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
        var pixel = Vector3F.Project(inRender, 0, 0, camera.Width, camera.Height, 0, 1,
            camera.ViewMatrix * camera.ProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }
}
