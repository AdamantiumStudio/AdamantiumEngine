using System;
using System.Collections.Generic;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Streaming;

/// <summary>A square on the X-Z plane, centered on nought, cut as a tree of squares: the root is the whole square, each
/// cell's four children its quarters, down to <see cref="Depth"/>. A cell's key counts along X and along Z. A cell is cut
/// while an observer is nearer to it than <see cref="RefineDistance"/> of its widths - the same share of the screen at
/// every level. How high a cell's content reaches, once known (<see cref="SetHeights"/>), counts in its distance; until
/// then, its nearest known parent's does.</summary>
public sealed class QuadTreePartition : ISpacePartition
{
    /// <summary>The share of its width an observer must be nearer than for a cell to be cut, unless told otherwise.</summary>
    public const double DefaultRefineDistance = 1.875;

    /// <summary>The most levels below the root a tree may have.</summary>
    public const int MostDepth = 30;

    private readonly Dictionary<CellKey, VerticalRange> heights = new();
    // The cells still to look at while choosing: reused, so choosing allocates nothing. From one thread at a time.
    private readonly Stack<CellKey> pending = new();
    // The most a cell of each level was ever known to reach from its lowest to its highest: how far a cell reaches
    // (ReachOf).
    private readonly double[] spans = new double[MostDepth + 1];

    /// <summary>A tree over a square <paramref name="width"/> wide, cut <paramref name="depth"/> levels below its root.
    /// </summary>
    public QuadTreePartition(double width, int depth, double refineDistance = DefaultRefineDistance)
    {
        if (!double.IsFinite(width) || width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), width, "A tree covers a square of some width.");

        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(depth, MostDepth);
        if (!double.IsFinite(refineDistance) || refineDistance <= 0)
            throw new ArgumentOutOfRangeException(nameof(refineDistance), refineDistance, "Cells are cut within some distance.");

        Width = width;
        Depth = depth;
        RefineDistance = refineDistance;
    }

    /// <summary>How wide the whole square is.</summary>
    public double Width { get; }

    /// <summary>How many levels below the root the finest cells are.</summary>
    public int Depth { get; }

    /// <summary>The share of its width an observer must be nearer than for a cell to be cut.</summary>
    public double RefineDistance { get; }

    /// <summary>The root: the whole square.</summary>
    public static CellKey Root => new(0, 0, 0);

    /// <summary>How wide a cell of <paramref name="level"/> is.</summary>
    public double WidthOf(int level) => Width / (1L << level);

    /// <summary>Where <paramref name="cell"/>'s center is along X.</summary>
    public double CenterXOf(CellKey cell) => (cell.X + 0.5) * WidthOf(cell.Level) - Width * 0.5;

    /// <summary>Where <paramref name="cell"/>'s center is along Z.</summary>
    public double CenterZOf(CellKey cell) => (cell.Y + 0.5) * WidthOf(cell.Level) - Width * 0.5;

    /// <summary>Records how low and how high <paramref name="cell"/>'s content reaches, along Y: its distance is measured
    /// to that box from then on, its children's too until theirs is known.</summary>
    public void SetHeights(CellKey cell, double low, double high)
    {
        var range = new VerticalRange(Math.Min(low, high), Math.Max(low, high));
        heights[cell] = range;
        spans[cell.Level] = Math.Max(spans[cell.Level], range.High - range.Low);
    }

    /// <summary>How far apart two points of a cell of <paramref name="level"/> may be at the most: across its square,
    /// corner to corner, and as far up as a cell of the level was ever known to reach. A cell is cut once an observer is
    /// nearer to it than <see cref="RefineDistance"/> of its width: its content is no farther than that and its reach.
    /// </summary>
    public double ReachOf(int level) => Math.Sqrt(2) * WidthOf(level) + spans[level];

    /// <summary>Forgets <paramref name="cell"/>'s heights: its content let go.</summary>
    public void ForgetHeights(CellKey cell) => heights.Remove(cell);

    public void GetRoots(ICollection<CellKey> roots) => roots.Add(Root);

    public bool TryGetParent(CellKey cell, out CellKey parent)
    {
        if (cell.Level <= 0)
        {
            parent = default;
            return false;
        }

        parent = new CellKey(cell.Level - 1, cell.X >> 1, cell.Y >> 1);
        return true;
    }

    public void GetChildren(CellKey cell, ICollection<CellKey> children)
    {
        if (cell.Level >= Depth)
            return;

        var level = cell.Level + 1;
        var x = cell.X * 2;
        var y = cell.Y * 2;
        children.Add(new CellKey(level, x, y));
        children.Add(new CellKey(level, x + 1, y));
        children.Add(new CellKey(level, x, y + 1));
        children.Add(new CellKey(level, x + 1, y + 1));
    }

    public void GetNeighbors(CellKey cell, ICollection<CellKey> neighbors)
    {
        var last = (1L << cell.Level) - 1;
        if (cell.X > 0)
            neighbors.Add(cell with { X = cell.X - 1 });
        if (cell.X < last)
            neighbors.Add(cell with { X = cell.X + 1 });
        if (cell.Y > 0)
            neighbors.Add(cell with { Y = cell.Y - 1 });
        if (cell.Y < last)
            neighbors.Add(cell with { Y = cell.Y + 1 });
    }

    public void Select(IReadOnlyList<StreamingObserver> observers, double detail, ICollection<CellKey> selected)
    {
        var cells = pending;
        cells.Clear();
        cells.Push(Root);
        while (cells.Count > 0)
        {
            var cell = cells.Pop();
            if (cell.Level >= Depth || NearestDistance(cell, observers) >= RefineDistance * detail * WidthOf(cell.Level))
            {
                selected.Add(cell);
                continue;
            }

            var level = cell.Level + 1;
            var x = cell.X * 2;
            var y = cell.Y * 2;
            cells.Push(new CellKey(level, x + 1, y + 1));
            cells.Push(new CellKey(level, x, y + 1));
            cells.Push(new CellKey(level, x + 1, y));
            cells.Push(new CellKey(level, x, y));
        }
    }

    public double ErrorOf(CellKey cell, IReadOnlyList<StreamingObserver> observers)
    {
        var width = WidthOf(cell.Level);
        return width / Math.Max(NearestDistance(cell, observers), width * 1e-3);
    }

    /// <summary>How far the nearest of <paramref name="observers"/> is from <paramref name="cell"/>'s box: its square, as
    /// low and as high as its content is known to reach; infinitely far with none.</summary>
    public double NearestDistance(CellKey cell, IReadOnlyList<StreamingObserver> observers)
    {
        var half = WidthOf(cell.Level) * 0.5;
        var centerX = CenterXOf(cell);
        var centerZ = CenterZOf(cell);
        var range = HeightsOf(cell);
        var nearest = double.PositiveInfinity;
        // By number: an enumerator of the interface is allocated, for each cell looked at.
        for (var index = 0; index < observers.Count; index++)
        {
            var at = observers[index].Position;
            var dx = Math.Max(Math.Abs(at.X - centerX) - half, 0);
            var dz = Math.Max(Math.Abs(at.Z - centerZ) - half, 0);
            var dy = at.Y < range.Low ? range.Low - at.Y : at.Y > range.High ? at.Y - range.High : 0;
            nearest = Math.Min(nearest, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }

        return nearest;
    }

    // The cell's own heights, else its nearest parent's that are known; flat at nought with none.
    private VerticalRange HeightsOf(CellKey cell)
    {
        while (true)
        {
            if (heights.TryGetValue(cell, out var range))
                return range;

            if (!TryGetParent(cell, out cell))
                return default;
        }
    }
}
