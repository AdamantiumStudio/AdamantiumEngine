using System;
using System.Linq;
using Adamantium.Engine.Streaming;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A streamer keeps a source's cells made around its observers: the roots first, then those that hold up what
/// looks coarsest, a few a frame, a made parent standing in for children still being made, cells made before for a
/// parent, and nothing held that no one wants.</summary>
[TestFixture]
public class CellStreamerTests
{
    private static StreamingObserver[] At(double x, double z) => [new(new Vector3<double>(x, 2, z))];

    [Test]
    public void TheRoot_IsAskedForFirst_AndAFewAFrame()
    {
        var tree = new QuadTreePartition(1024, 5);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 4 };

        streamer.Update(At(0, 0));

        Assert.That(source.Asked, Has.Count.EqualTo(4));
        Assert.That(source.Asked[0], Is.EqualTo(QuadTreePartition.Root));
        Assert.That(source.Asked.Skip(1).Select(cell => cell.Level), Is.Ordered);
        Assert.That(source.Shown, Is.Empty, "nothing is made yet");
        Assert.That(streamer.IsComplete, Is.False);
    }

    // The fine cells under the observer before the coarse ones far off, a parent still before its children.
    [Test]
    public void TheCellsUnderTheObserver_AreAskedForBeforeCoarseOnesFarOff()
    {
        var tree = new QuadTreePartition(1024, 5);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 1000, MostLoading = 1000 };
        var observer = At(-500, -500);

        streamer.Update(observer);

        var asked = source.Asked.ToList();
        Assert.That(asked[0], Is.EqualTo(QuadTreePartition.Root));
        var finestUnder = asked.First(cell => cell.Level == tree.Depth);
        var coarseFarOff = asked.Last(cell => cell.Level == 2);
        Assert.That(asked.IndexOf(finestUnder), Is.LessThan(asked.IndexOf(coarseFarOff)));
        foreach (var cell in asked.Skip(1))
        {
            Assert.That(tree.TryGetParent(cell, out var parent), Is.True);
            Assert.That(asked.IndexOf(parent), Is.LessThan(asked.IndexOf(cell)), $"{cell}'s parent first");
        }
    }

    [Test]
    public void AMadeRoot_StandsInForCellsStillBeingMade_ThenTheyShow()
    {
        var tree = new QuadTreePartition(1024, 4);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 1 };

        streamer.Update(At(0, 0));
        source.MakeAll();
        streamer.Update(At(0, 0));
        Assert.That(source.Shown, Is.EqualTo(new[] { QuadTreePartition.Root }));

        // Every cell asked for and made: the chosen ones show, the root stands in no more.
        for (var frame = 0; frame < 200 && !streamer.IsComplete; frame++)
        {
            source.MakeAll();
            streamer.Update(At(0, 0));
        }

        Assert.That(streamer.IsComplete, Is.True);
        var selected = new System.Collections.Generic.HashSet<CellKey>();
        tree.Select(At(0, 0), 1, selected);
        Assert.That(source.Shown, Is.EquivalentTo(selected));
    }

    [Test]
    public void TheGroundUnderAnObserverComeFromAfar_GetsFinerAsItIsAskedFor()
    {
        var tree = new QuadTreePartition(16384, 10);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 4, MostLoading = 1000 };
        var observer = At(100, 100);

        for (var frame = 0; !streamer.IsComplete; frame++)
        {
            Assert.That(frame, Is.LessThan(1000));
            streamer.Update(observer);
            source.MakeAll();
            streamer.Update(observer);
            if (source.Shown.Count == 0)
                continue;

            var finestShown = source.Shown.Max(cell => cell.Level);
            Assert.That(source.Asked.Max(cell => cell.Level), Is.LessThanOrEqualTo(finestShown + 2),
                $"frame {frame}: finer cells asked for than could show");
        }
    }

    // The cells over the chosen ones are made first: while finer ones are made, the ground shows as fine as it is ready
    // place by place - not the root alone until every chosen cell is.
    [Test]
    public void WhileFinerCellsAreMade_TheGroundShowsAsFineAsItIsReady()
    {
        var tree = new QuadTreePartition(1024, 5);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 5, MostLoading = 1000 };

        // The root and the first level asked for and made first, the rest not yet.
        streamer.Update(At(0, 0));
        source.MakeAll();
        streamer.Update(At(0, 0));

        Assert.That(source.Asked.Take(5).Select(cell => cell.Level), Is.EqualTo(new[] { 0, 1, 1, 1, 1 }));
        Assert.That(streamer.IsComplete, Is.False);
        Assert.That(streamer.IsCovered, Is.True, "the ground shows whole, the first level standing in");
        Assert.That(source.Shown.Select(cell => cell.Level), Is.All.EqualTo(1));
    }

    // While the observer moves and cells are made a few at a time, a finer cell is never drawn beside one more than a level
    // coarser - their edges could not meet.
    [Test]
    public void CellsDrawnSideBySide_AlwaysMeet()
    {
        var tree = new QuadTreePartition(1024, 6);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 6, MostLoading = 12 };
        var checkedEdges = 0;
        for (var frame = 0; frame < 400; frame++)
        {
            var observer = At(-450 + frame * 2.25, 120 * System.Math.Sin(frame * 0.05));
            streamer.Update(observer);
            checkedEdges += AssertDrawnCellsMeet(tree, source);
            // Half of what is being made is made each frame, the first asked first.
            foreach (var cell in source.Asked.Where(cell => source.Loading.Contains(cell) && !source.Made.Contains(cell))
                         .Take(3).ToList())
                source.Made.Add(cell);
        }

        Assert.That(checkedEdges, Is.GreaterThan(0), "coarser cells were drawn beside finer ones");
    }

    // A mountain brings its cells nearer an observer above the flat ground beside it, so the partition cuts them many levels
    // finer than their flat neighbors: the flat ones are cut to meet them - the mountain's detail by the observer stays, not
    // given way to a coarse ancestor.
    [Test]
    public void BesideAMountain_TheDetailByTheObserverStays()
    {
        var tree = new QuadTreePartition(1024, 8);
        var mountain = new CellKey(1, 0, 0);
        tree.SetHeights(mountain, 0, 300);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 1000, MostLoading = 1000 };
        StreamingObserver[] observer = [new(new Vector3<double>(1, 300, -100))];

        Settle(streamer, source, observer);

        var underfoot = source.Shown.Single(cell => Holds(tree, cell, -1.5, -101));
        Assert.That(underfoot.Level, Is.EqualTo(tree.Depth), "the mountain's cell by the observer is the finest");
        Assert.That(AssertDrawnCellsMeet(tree, source), Is.GreaterThan(0));
    }

    private static bool Holds(QuadTreePartition tree, CellKey cell, double x, double z)
    {
        var half = tree.WidthOf(cell.Level) * 0.5;
        return System.Math.Abs(x - tree.CenterXOf(cell)) <= half && System.Math.Abs(z - tree.CenterZOf(cell)) <= half;
    }

    // Every drawn cell beside a coarser drawn one is a level finer; answers how many such edges there were.
    private static int AssertDrawnCellsMeet(QuadTreePartition tree, RecordingCellSource source)
    {
        var neighbors = new System.Collections.Generic.List<CellKey>();
        var edges = 0;
        foreach (var cell in source.Shown)
        {
            neighbors.Clear();
            tree.GetNeighbors(cell, neighbors);
            foreach (var neighbor in neighbors)
            {
                var over = neighbor;
                while (!source.Shown.Contains(over) && tree.TryGetParent(over, out over))
                {
                }

                if (!source.Shown.Contains(over) || over.Level >= cell.Level)
                    continue;

                edges++;
                Assert.That(cell.Level - over.Level, Is.EqualTo(1), $"{cell} beside {over}");
            }
        }

        return edges;
    }

    [Test]
    public void NothingMade_CoversNothing()
    {
        var tree = new QuadTreePartition(1024, 3);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source);

        streamer.Update(At(0, 0));

        Assert.That(streamer.IsCovered, Is.False);
    }

    [TestCase(0.0)]
    [TestCase(0.5)]
    [TestCase(double.NaN)]
    public void AHysteresisBelowOne_IsRefused(double hysteresis)
    {
        var tree = new QuadTreePartition(1024, 3);

        Assert.Throws<System.ArgumentOutOfRangeException>(() => _ = new CellStreamer(tree, new RecordingCellSource())
        {
            Hysteresis = hysteresis
        });
    }

    [Test]
    public void CellsMadeBefore_ShowForACoarserCell_UntilItIsMade()
    {
        var tree = new QuadTreePartition(1024, 4);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 64, MostLoading = 1000 };
        Settle(streamer, source, At(0, 0));
        var near = source.Shown.ToHashSet();

        // A little away, the finest cells nearby become coarser ones, not made yet: the fine ones still show.
        var away = At(tree.WidthOf(4) * 2.5, 0);
        streamer.Update(away);
        Assert.That(source.Shown.Count, Is.GreaterThan(0));
        var selected = new System.Collections.Generic.HashSet<CellKey>();
        tree.Select(away, 1, selected);
        var unmade = selected.Where(cell => !source.Made.Contains(cell)).ToList();
        Assert.That(unmade, Is.Not.Empty);
        Assert.That(source.Shown.Overlaps(near), Is.True, "what was made before fills in");
        AssertDrawnCellsMeet(tree, source);

        Settle(streamer, source, away);
        Assert.That(source.Shown, Is.EquivalentTo(selected));
    }

    [Test]
    public void FarAway_WhatNoOneWants_IsLetGo()
    {
        var tree = new QuadTreePartition(1024, 4);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 64, MostLoading = 1000 };
        Settle(streamer, source, At(-400, -400));
        var finest = source.Shown.Where(cell => cell.Level == tree.Depth).ToList();
        Assert.That(finest, Is.Not.Empty);

        Settle(streamer, source, At(400, 400));

        Assert.That(source.LetGo, Is.SupersetOf(finest));
        Assert.That(streamer.Loaded, Does.Contain(QuadTreePartition.Root), "the root always stays");
        Assert.That(streamer.Loaded.Count, Is.EqualTo(source.Made.Count + source.Loading.Count(cell => !source.Made.Contains(cell))));
    }

    [Test]
    public void ABorderCrossedBackAndForth_LetsNothingGo()
    {
        var tree = new QuadTreePartition(1024, 4);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 64, MostLoading = 1000 };
        // Just inside the distance at which the root's first child is cut, then just outside it.
        var inside = tree.WidthOf(1) * tree.RefineDistance * 0.99;
        var outside = tree.WidthOf(1) * tree.RefineDistance * 1.01;
        var corner = -tree.Width * 0.5;
        Settle(streamer, source, At(corner - inside, 0));
        Settle(streamer, source, At(corner - outside, 0));
        source.LetGo.Clear();

        for (var crossing = 0; crossing < 4; crossing++)
        {
            Settle(streamer, source, At(corner - inside, 0));
            Settle(streamer, source, At(corner - outside, 0));
        }

        Assert.That(source.LetGo, Is.Empty);
    }

    // The flat cells cut only to meet a mountain's finer ones stay across a border as the mountain's do.
    [Test]
    public void BesideAMountain_ABorderCrossedBackAndForth_LetsNothingGo()
    {
        var tree = new QuadTreePartition(1024, 8);
        tree.SetHeights(new CellKey(1, 0, 0), 0, 300);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 1000, MostLoading = 1000 };
        // Just inside the distance at which the mountain's cells of level six by its edge are cut, then just outside it.
        var inside = tree.WidthOf(6) * tree.RefineDistance * 0.99;
        var outside = tree.WidthOf(6) * tree.RefineDistance * 1.01;
        StreamingObserver[] At(double x) => [new(new Vector3<double>(x, 300, -100))];
        Settle(streamer, source, At(inside));
        Settle(streamer, source, At(outside));
        source.LetGo.Clear();

        for (var crossing = 0; crossing < 4; crossing++)
        {
            Settle(streamer, source, At(inside));
            Settle(streamer, source, At(outside));
        }

        Assert.That(source.LetGo, Is.Empty);
    }

    [Test]
    public void Clear_LetsEveryCellGo()
    {
        var tree = new QuadTreePartition(1024, 3);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 64 };
        Settle(streamer, source, At(0, 0));

        streamer.Clear();

        Assert.That(streamer.Loaded, Is.Empty);
        Assert.That(source.Shown, Is.Empty);
        Assert.That(source.Made, Is.Empty);
    }

    [Test]
    public void StandingStill_WithCellsHeldThatAreNoLongerWanted_AFrameTakesHardlyAnyMemory()
    {
        var tree = new QuadTreePartition(4096, 8);
        var source = new RecordingCellSource();
        var streamer = new CellStreamer(tree, source) { MostLoadsAFrame = 1000, MostLoading = 1000 };
        var edge = tree.WidthOf(6) * tree.RefineDistance;
        Settle(streamer, source, At(edge * 0.99, 0));
        var standing = At(edge * 1.01, 0);
        Settle(streamer, source, standing);
        Assert.That(streamer.Loaded, Has.Count.GreaterThan(streamer.Shown.Count));

        streamer.Update(standing);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 10; frame++)
            streamer.Update(standing);

        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(1024));
    }

    // Frames until every cell chosen shows itself, every cell asked for made at once.
    private static void Settle(CellStreamer streamer, RecordingCellSource source, StreamingObserver[] observers)
    {
        for (var frame = 0; frame < 100; frame++)
        {
            streamer.Update(observers);
            if (streamer.IsComplete && source.Loading.All(source.Made.Contains))
                return;

            source.MakeAll();
        }

        Assert.Fail("the streamer never settled");
    }
}
