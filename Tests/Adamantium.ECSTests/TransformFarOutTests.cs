using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

// A hierarchy far from the world's origin stands, and is drawn against a camera beside it, as the same one does near
// it: nothing far out is rounded before the way from a near origin is taken.
[TestFixture]
public class TransformFarOutTests
{
    private static readonly Vector3<double> CameraFromRoot = new(0.5, -2, -10);

    [TestCase(1e6)]
    [TestCase(1e9)]
    [TestCase(4.9e13)]
    [TestCase(1e21)]
    public void AHierarchyFarOut_StandsAndIsDrawnAsNearTheOrigin(double meters)
    {
        var far = new WorldPosition(meters, -meters / 2, meters);
        var scene = new PickScene();
        var (farRoot, farChild, farLeaf) = Hierarchy(far);
        var (nearRoot, nearChild, nearLeaf) = Hierarchy(WorldPosition.Zero);
        Place(scene.Camera, farRoot, far + CameraFromRoot);
        Place(scene.Camera, nearRoot, WorldPosition.Zero + CameraFromRoot);

        Assert.Multiple(() =>
        {
            AssertNear(farChild.Transform.WorldPosition - far,
                nearChild.Transform.WorldPosition.ToVector(), "the child");
            AssertNear(farLeaf.Transform.WorldPosition - far, nearLeaf.Transform.WorldPosition.ToVector(), "the leaf");
            AssertDrawnAlike(farLeaf.Transform.GetMetadata(scene.Camera).WorldMatrixF,
                nearLeaf.Transform.GetMetadata(scene.Camera).WorldMatrixF);
        });
    }

    private static (Entity Root, Entity Child, Entity Leaf) Hierarchy(WorldPosition at)
    {
        var root = new Entity(null, "Root");
        root.Transform.Position = at;
        root.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(90)).As<double>();
        root.Transform.BaseScale = new Vector3F(2);
        var child = new Entity(root, "Child");
        child.Transform.Position = new WorldPosition(1, 2, 3);
        child.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, 0.4f).As<double>();
        var leaf = new Entity(child, "Leaf");
        leaf.Transform.Position = new WorldPosition(0.000001, 0.5, 0);
        return (root, child, leaf);
    }

    private static void Place(Camera camera, Entity root, WorldPosition cameraWorld)
    {
        root.TraverseByLayer(current =>
        {
            var parentWorld = current.Owner?.Transform.GetMetadata(camera).World;
            current.Transform.CalculateFinalTransform(camera, parentWorld, cameraWorld);
        });
    }

    // A nanometer is what a position holds.
    private static void AssertNear(Vector3<double> actual, Vector3<double> expected, string what) =>
        Assert.That((actual - expected).Length(), Is.LessThan(2e-9), $"{what}: {actual} against {expected}");

    private static void AssertDrawnAlike(Matrix4x4F actual, Matrix4x4F expected)
    {
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                Assert.That(actual[row, column], Is.EqualTo(expected[row, column]).Within(1e-5f),
                    $"M{row + 1}{column + 1}");
            }
        }
    }
}
