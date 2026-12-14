using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

[TestFixture]
public class WorldPlacementTests
{
    [Test]
    public void WorldPosition_IsWhereTheRenderPutsTheOrigin()
    {
        var scene = new PickScene();
        var parent = new Entity(null, "Parent");
        parent.Transform.Position = new WorldPosition(3, 0, 0);
        parent.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(90)).As<double>();
        parent.Transform.BaseScale = new Vector3F(2);
        parent.Transform.Pivot = parent.Transform.Position + new Vector3<double>(0, 0, 4);
        var child = new Entity(parent, "Child");
        child.Transform.Position = new WorldPosition(1, 0, 0);
        scene.Place(parent);

        var rendered = new WorldPosition(child.Transform.GetMetadata(scene.Camera).AbsoluteWorld.TranslationVector);

        Assert.That((child.Transform.WorldPosition - rendered).Length(), Is.LessThan(1e-4));
    }

    [Test]
    public void AChildAPlanetAway_OnATurnedParent_IsWhereTheTurnPutsIt_ToAMicrometre()
    {
        // A float turn is off by ~3e-8 rad: 0.3 m on a child 10 000 km out.
        var scene = new PickScene();
        var turn = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.Normalize(new Vector3<double>(0.3, 1, 0.2)), 0.7);
        var parent = new Entity(null, "Planet");
        parent.Transform.Position = new WorldPosition(5e9, 0, 0);
        parent.Transform.Rotation = turn;
        var child = new Entity(parent, "Moon");
        child.Transform.Position = new WorldPosition(1e7, 0, 0);
        scene.Place(parent);

        var expected = parent.Transform.Position + Vector3<double>.Transform(new Vector3<double>(1e7, 0, 0), turn);

        Assert.That((child.Transform.WorldPosition - expected).Length(), Is.LessThan(1e-6));
    }

    [Test]
    public void CenterAbsolute_IsWhereTheRenderPutsTheCenter()
    {
        var scene = new PickScene();
        var model = new Entity(null, "Model");
        PickScene.Bounds(model, new Vector3F(-1, 4, -1), new Vector3F(1, 6, 1));
        model.Transform.BaseScale = new Vector3F(0.01f);
        model.Transform.Position = new WorldPosition(0, 0, 10);
        model.Transform.Pivot = model.Transform.Position + new Vector3<double>(0, 5, 0);
        scene.Place(model);

        var world = model.Transform.GetMetadata(scene.Camera).AbsoluteWorld.As<float>();
        var rendered = Vector3F.TransformCoordinate(model.GetComponent<Collider>().Position, world);

        Assert.That((model.GetCenterAbsolute().OffsetFrom(WorldPosition.Zero) - rendered).Length(), Is.LessThan(1e-4f));
    }
}
