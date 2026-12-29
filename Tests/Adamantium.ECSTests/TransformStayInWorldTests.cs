using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>An entity moved under another owner - dragged into a group in a hierarchy - stays where it stands.</summary>
[TestFixture]
public class TransformStayInWorldTests
{
    [Test]
    public void MovedIntoAGroupAndOutAgain_TheEntityStaysWhereItStands()
    {
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        var group = new Entity(null, "Group");
        group.Transform.Position = new WorldPosition(5, -1, 2);
        group.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(90f)).As<double>();
        group.Transform.ScaleFactor = new Vector3F(2);
        var entity = new Entity(null, "Entity");
        entity.Transform.Position = new WorldPosition(1, 2, 3);
        entity.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, 0.4f).As<double>();
        world.EntityManager.AddEntity(group);
        world.EntityManager.AddEntity(entity);
        world.ForceUpdate();
        var standing = entity.Transform.GetWorldMatrixF(WorldPosition.Zero);

        entity.Transform.StayInWorldUnder(group);
        world.EntityManager.SetOwner(entity, group);
        var inGroup = entity.Transform.GetWorldMatrixF(WorldPosition.Zero);

        entity.Transform.StayInWorldUnder(null);
        world.EntityManager.RemoveOwner(entity);
        var outAgain = entity.Transform.GetWorldMatrixF(WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            AssertSame(inGroup, standing, "in the group");
            AssertSame(outAgain, standing, "out of it again");
            Assert.That(entity.Transform.ScaleFactor.X, Is.EqualTo(1).Within(1e-4), "the group's scale undone");
        });
    }

    // Far out the entity and its group are put through each other about the group: it stays to the micrometer, and out
    // of the group again it is back exactly where it stood.
    [TestCase(1e9)]
    [TestCase(1e21)]
    public void MovedIntoAGroupFarFromTheOrigin_TheEntityStaysWhereItStands(double meters)
    {
        var far = new WorldPosition(meters, meters / 2, -meters);
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        var group = new Entity(null, "Group");
        group.Transform.Position = far + new Vector3<double>(5, -1, 2);
        group.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(90f)).As<double>();
        var entity = new Entity(null, "Entity");
        entity.Transform.Position = far + new Vector3<double>(1.003, 2, 3);
        world.EntityManager.AddEntity(group);
        world.EntityManager.AddEntity(entity);
        world.ForceUpdate();
        var standing = entity.Transform.WorldPosition;

        entity.Transform.StayInWorldUnder(group);
        world.EntityManager.SetOwner(entity, group);
        var inGroup = entity.Transform.WorldPosition;

        entity.Transform.StayInWorldUnder(null);
        world.EntityManager.RemoveOwner(entity);
        var outAgain = entity.Transform.Position;

        Assert.Multiple(() =>
        {
            Assert.That((inGroup - standing).Length(), Is.LessThan(1e-6),
                $"moved by {(inGroup - standing).Length()} m");
            Assert.That((outAgain - standing).Length(), Is.LessThan(1e-6),
                $"out again, moved by {(outAgain - standing).Length()} m");
        });
    }

    // Its shape is its own: a pivot turned under an uneven scale, a mirror - left as they are, only the group's turn and
    // even scale joining in.
    [TestCase(false)]
    [TestCase(true)]
    public void AnEntityShapedByItsPivotOrMirrored_StaysAsItIs(bool mirrored)
    {
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        var group = new Entity(null, "Group");
        group.Transform.Position = new WorldPosition(5, 0, 0);
        group.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitZ, 0.7f).As<double>();
        group.Transform.ScaleFactor = new Vector3F(1.5f);
        var entity = new Entity(null, "Entity");
        entity.Transform.ScaleFactor = mirrored ? new Vector3F(-1, 1, 1) : new Vector3F(3, 1, 1);
        entity.Transform.PivotRotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitZ, float.DegreesToRadians(45f)).As<double>();
        entity.Transform.Position = new WorldPosition(1, 2, 0);
        world.EntityManager.AddEntity(group);
        world.EntityManager.AddEntity(entity);
        world.ForceUpdate();
        var standing = entity.Transform.GetWorldMatrixF(WorldPosition.Zero);

        var stays = entity.Transform.StayInWorldUnder(group);
        world.EntityManager.SetOwner(entity, group);

        Assert.That(stays, Is.True);
        AssertSame(entity.Transform.GetWorldMatrixF(WorldPosition.Zero), standing,
            mirrored ? "mirrored" : "pivot turned");
    }

    [Test]
    public void UnderAFlattenedOwner_NothingCouldKeepIt_AndTheTransformIsLeft()
    {
        var group = new Entity(null, "Group");
        group.Transform.ScaleFactor = new Vector3F(1, 0, 1);
        var entity = new Entity(null, "Entity");
        entity.Transform.Position = new WorldPosition(1, 2, 3);

        var stays = entity.Transform.StayInWorldUnder(group);

        Assert.Multiple(() =>
        {
            Assert.That(stays, Is.False);
            Assert.That(entity.Transform.Position, Is.EqualTo(new WorldPosition(1, 2, 3)));
        });
    }

    [Test]
    public void BetweenOwnersThatStandAlike_TheTransformIsLeftAsItIs()
    {
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());
        var group = new Entity(null, "Group");
        var entity = new Entity(null, "Entity");
        entity.Transform.Position = new WorldPosition(123456.789, 2, 3);
        world.EntityManager.AddEntity(group);
        world.EntityManager.AddEntity(entity);
        world.ForceUpdate();

        entity.Transform.StayInWorldUnder(group);

        Assert.That(entity.Transform.Position, Is.EqualTo(new WorldPosition(123456.789, 2, 3)), "no float round trip");
    }

    private static void AssertSame(Matrix4x4F actual, Matrix4x4F expected, string when)
    {
        var a = actual.ToArray();
        var e = expected.ToArray();
        for (var i = 0; i < a.Length; i++)
        {
            Assert.That(a[i], Is.EqualTo(e[i]).Within(1e-3), $"{when}: element {i}");
        }
    }
}
