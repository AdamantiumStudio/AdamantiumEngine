using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Engine.Streaming;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A tree of squares cut around its observers: the cells it chooses fill the square once over, finest near an
/// observer, never more than a level apart side by side.</summary>
[TestFixture]
public class QuadTreePartitionTests
{
    private static StreamingObserver[] At(double x, double y, double z) => [new(new Vector3<double>(x, y, z))];

    // A cell reaches across its square corner to corner, and as far up as a cell of its level was known to reach.
    [Test]
    public void ACellOfALevel_ReachesAcrossItsSquare_AndAsHighAsTheLevelIsKnownToRise()
    {
        var tree = new QuadTreePartition(1024, 6);
        var flat = tree.ReachOf(3);

        tree.SetHeights(new CellKey(3, 2, 5), -40, 260);
        tree.SetHeights(new CellKey(3, 1, 1), 0, 100);

        Assert.Multiple(() =>
        {
            Assert.That(flat, Is.EqualTo(Math.Sqrt(2) * 128).Within(1e-9));
            Assert.That(tree.ReachOf(3), Is.EqualTo(Math.Sqrt(2) * 128 + 300).Within(1e-9));
            Assert.That(tree.ReachOf(2), Is.EqualTo(Math.Sqrt(2) * 256).Within(1e-9), "another level's own");
        });
    }

    [Test]
    public void NoObserver_ChoosesTheRootAlone()
    {
        var tree = new QuadTreePartition(1024, 6);
        var selected = new List<CellKey>();

        tree.Select([], 1, selected);

        Assert.That(selected, Is.EqualTo(new[] { QuadTreePartition.Root }));
    }

    [TestCase(0, 0)]
    [TestCase(300, -120)]
    [TestCase(511, 511)]
    [TestCase(5000, 0)]
    public void TheCellsChosen_FillTheSquareOnceOver(double x, double z)
    {
        var tree = new QuadTreePartition(1024, 6);
        var selected = new List<CellKey>();

        tree.Select(At(x, 10, z), 1, selected);

        // Counted on the finest level: each cell covers its share of it, and no finest cell is covered twice.
        var finest = 1L << tree.Depth;
        var covered = new HashSet<(long, long)>();
        foreach (var cell in selected)
        {
            var span = 1L << (tree.Depth - cell.Level);
            for (var column = cell.X * span; column < (cell.X + 1) * span; column++)
            {
                for (var row = cell.Y * span; row < (cell.Y + 1) * span; row++)
                    Assert.That(covered.Add((column, row)), Is.True, $"{cell} overlaps another");
            }
        }

        Assert.That(covered, Has.Count.EqualTo(finest * finest));
    }

    [Test]
    public void TheFinestCells_AreNearTheObserver()
    {
        var tree = new QuadTreePartition(1024, 6);
        var selected = new List<CellKey>();

        tree.Select(At(100, 2, 100), 1, selected);

        var finest = selected.Where(cell => cell.Level == tree.Depth).ToList();
        Assert.That(finest, Is.Not.Empty);
        Assert.That(finest.Any(cell => Math.Abs(tree.CenterXOf(cell) - 100) < tree.WidthOf(tree.Depth)
                                       && Math.Abs(tree.CenterZOf(cell) - 100) < tree.WidthOf(tree.Depth)), Is.True);
        Assert.That(selected.Any(cell => cell.Level < tree.Depth - 2), Is.True, "far away, cells are coarse");
    }

    [TestCase(0, 0)]
    [TestCase(37, 410)]
    [TestCase(-500, -500)]
    public void CellsSideBySide_AreNeverMoreThanALevelApart(double x, double z)
    {
        var tree = new QuadTreePartition(1024, 7);
        var selected = new List<CellKey>();
        tree.Select(At(x, 3, z), 1, selected);

        // Each finest cell's level, then every pair of finest neighbours compared.
        var finest = 1L << tree.Depth;
        var levels = new int[finest, finest];
        foreach (var cell in selected)
        {
            var span = 1L << (tree.Depth - cell.Level);
            for (var column = cell.X * span; column < (cell.X + 1) * span; column++)
            {
                for (var row = cell.Y * span; row < (cell.Y + 1) * span; row++)
                    levels[column, row] = cell.Level;
            }
        }

        for (var column = 0; column < finest; column++)
        {
            for (var row = 0; row < finest; row++)
            {
                if (column + 1 < finest)
                    Assert.That(Math.Abs(levels[column, row] - levels[column + 1, row]), Is.LessThanOrEqualTo(1));
                if (row + 1 < finest)
                    Assert.That(Math.Abs(levels[column, row] - levels[column, row + 1]), Is.LessThanOrEqualTo(1));
            }
        }
    }

    [Test]
    public void AHighObserver_SeesCoarserCells_UnlessTheGroundReachesUp()
    {
        var tree = new QuadTreePartition(1024, 6);
        var low = new List<CellKey>();
        var high = new List<CellKey>();
        tree.Select(At(0, 5, 0), 1, low);
        tree.Select(At(0, 400, 0), 1, high);
        Assert.That(high.Max(cell => cell.Level), Is.LessThan(low.Max(cell => cell.Level)));

        // The root's content known to reach up to the observer: it is as near as on the ground.
        tree.SetHeights(QuadTreePartition.Root, 0, 400);
        var reached = new List<CellKey>();
        tree.Select(At(0, 400, 0), 1, reached);
        Assert.That(reached.Max(cell => cell.Level), Is.EqualTo(low.Max(cell => cell.Level)));
    }

    [Test]
    public void MoreDetail_ChoosesFinerCellsFartherAway()
    {
        var tree = new QuadTreePartition(1024, 6);
        var normal = new List<CellKey>();
        var finer = new List<CellKey>();

        tree.Select(At(0, 2, 0), 1, normal);
        tree.Select(At(0, 2, 0), 1.5, finer);

        Assert.That(finer.Count, Is.GreaterThan(normal.Count));
    }

    [Test]
    public void ParentsAndChildren_AreOfOneAnother()
    {
        var tree = new QuadTreePartition(64, 3);
        var children = new List<CellKey>();
        tree.GetChildren(new CellKey(1, 1, 0), children);

        Assert.That(children, Is.EquivalentTo(new[] { new CellKey(2, 2, 0), new CellKey(2, 3, 0), new CellKey(2, 2, 1), new CellKey(2, 3, 1) }));
        foreach (var child in children)
        {
            Assert.That(tree.TryGetParent(child, out var parent), Is.True);
            Assert.That(parent, Is.EqualTo(new CellKey(1, 1, 0)));
        }

        Assert.That(tree.TryGetParent(QuadTreePartition.Root, out _), Is.False);
        var none = new List<CellKey>();
        tree.GetChildren(new CellKey(3, 0, 0), none);
        Assert.That(none, Is.Empty);
    }

    [Test]
    public void ACellsNeighbours_AreOfItsLevel_BesideItsSides_WithinTheSquare()
    {
        var tree = new QuadTreePartition(1024, 3);
        var inside = new List<CellKey>();
        var corner = new List<CellKey>();
        var root = new List<CellKey>();

        tree.GetNeighbours(new CellKey(2, 1, 2), inside);
        tree.GetNeighbours(new CellKey(2, 3, 0), corner);
        tree.GetNeighbours(QuadTreePartition.Root, root);

        Assert.That(inside, Is.EquivalentTo(new[]
        {
            new CellKey(2, 0, 2), new CellKey(2, 2, 2), new CellKey(2, 1, 1), new CellKey(2, 1, 3)
        }));
        Assert.That(corner, Is.EquivalentTo(new[] { new CellKey(2, 2, 0), new CellKey(2, 3, 1) }));
        Assert.That(root, Is.Empty);
    }
}
