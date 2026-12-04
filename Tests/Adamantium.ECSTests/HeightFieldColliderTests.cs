using Adamantium.DarkMatter.Shapes;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A height field collider: ground given as heights, centered where the collider stands and carried by its
/// placement; a ray meets its cells, its outline draws them, and empty it holds nothing.</summary>
[TestFixture]
public class HeightFieldColliderTests
{
    // A slope: each column a metre higher than the one before, up being -Y.
    private static HeightFieldCollisionShape Slope()
    {
        var heights = new float[5 * 3];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 5; column++)
                heights[row * 5 + column] = -column;
        }

        return new HeightFieldCollisionShape(5, 3, heights, 1, 2);
    }

    [Test]
    public void ItsBox_IsTheGround_CenteredWhereItStands()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Slope());

        Assert.Multiple(() =>
        {
            Assert.That(collider.Bounds.Size.X, Is.EqualTo(4).Within(1e-5), "four cells along X");
            Assert.That(collider.Bounds.Size.Z, Is.EqualTo(4).Within(1e-5), "two cells of two metres along Z");
            Assert.That(collider.Bounds.Size.Y, Is.EqualTo(4).Within(1e-5), "from nought up to four metres");
            Assert.That(collider.Bounds.Center.X, Is.EqualTo(0).Within(1e-5));
        });
    }

    [Test]
    public void ARayMeetsTheGround_WhereThePlacementCarriesIt()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Slope());
        // Straight down from high above (up is -Y), at x = 1: the grid centered, that is column 3, three metres up.
        var down = new Ray<float>(new Vector3F(1, -10, 0.5f), Vector3F.UnitY);

        var meets = collider.Intersects(ref down, out var point);
        collider.Position = new Vector3F(0, 2, 0);
        var meetsMoved = collider.Intersects(ref down, out var moved);

        Assert.Multiple(() =>
        {
            Assert.That(meets, Is.True);
            Assert.That(point.Y, Is.EqualTo(-3).Within(1e-4));
            Assert.That(meetsMoved, Is.True);
            Assert.That(moved.Y, Is.EqualTo(-1).Within(1e-4), "moved two metres down");
        });
    }

    [Test]
    public void ItsOutline_DrawsEachCellsEdges()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Slope());
        collider.DisplayCollider = true;

        var outline = collider.Geometry ?? collider.GetType().GetMethod("BuildOutline",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(collider, null)
            as Adamantium.Graphics.Core.Models.Mesh;

        // Four edges along X on each of three rows, two along Z on each of five columns: 22 lines, two points each.
        Assert.That(outline!.Points, Has.Length.EqualTo(44));
    }

    // A sparser outline - a far piece of ground's - draws the lines of every other row and column, each through every
    // sample along it, the last row and column always; the outline shown is built anew for it, the cells untouched.
    [Test]
    public void ItsOutline_EveryStepthSample_IsBuiltAnewWhenTheStepChanges()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Slope());

        var fine = collider.GetVisualRepresentation().Points.Length;
        collider.OutlineStep = 2;
        var coarse = collider.GetVisualRepresentation().Points.Length;
        collider.OutlineStep = 0;

        Assert.Multiple(() =>
        {
            Assert.That(fine, Is.EqualTo(44));
            // Rows 0 and 2, four edges along X on each; columns 0, 2 and 4, two edges along Z on each: 14 lines.
            Assert.That(coarse, Is.EqualTo(28));
            Assert.That(collider.OutlineStep, Is.EqualTo(1), "never finer than every sample");
            Assert.That(collider.GetVisualRepresentation().Points, Has.Length.EqualTo(44));
            Assert.That(collider.Shape.ColumnCount, Is.EqualTo(5), "the collider keeps every cell");
        });
    }

    [Test]
    public void Empty_ItHoldsNothing()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Slope());
        collider.SetShape(null);
        var down = new Ray<float>(new Vector3F(1, -10, 0.5f), Vector3F.UnitY);

        Assert.Multiple(() =>
        {
            Assert.That(collider.Shape, Is.Null);
            Assert.That(collider.Intersects(ref down, out _), Is.False);
        });
    }
}
