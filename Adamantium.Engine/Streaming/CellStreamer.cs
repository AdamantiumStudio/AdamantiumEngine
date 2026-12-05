using System;
using System.Collections.Generic;

namespace Adamantium.Engine.Streaming;

/// <summary>Keeps a <see cref="ICellSource"/>'s cells made around observers, a frame at a time
/// (<see cref="Update"/>): the cells a <see cref="ISpacePartition"/> chooses for them are made - the coarsest first, then
/// those that look coarsest - a few a frame; each shows once made, a parent standing in for children still being made
/// and children made before for a parent; the rest are let go once even a partition a little finer or coarser
/// (<see cref="Hysteresis"/>) would not want them, so nothing flickers on a border. Only what is wanted is held.</summary>
public sealed class CellStreamer
{
    private readonly ISpacePartition partition;
    private readonly ICellSource source;
    // Every cell asked of the source and not let go - made or being made - and the cells over them.
    private readonly HashSet<CellKey> requested = new();
    private readonly HashSet<CellKey> overRequested = new();
    private readonly HashSet<CellKey> shown = new();
    private readonly HashSet<CellKey> selected = new();
    private readonly HashSet<CellKey> kept = new();
    private readonly HashSet<CellKey> showing = new();
    private readonly List<CellKey> drawn = [];
    private readonly List<CellKey> roots = [];
    private readonly List<CellKey> candidates = [];
    private readonly HashSet<CellKey> candidateSet = new();
    private readonly List<CellKey> released = [];
    private readonly Dictionary<CellKey, bool> ready = new();
    private readonly Dictionary<CellKey, double> errors = new();

    /// <summary>A streamer of <paramref name="source"/>'s cells over <paramref name="partition"/>, none made yet.
    /// </summary>
    public CellStreamer(ISpacePartition partition, ICellSource source)
    {
        this.partition = partition ?? throw new ArgumentNullException(nameof(partition));
        this.source = source ?? throw new ArgumentNullException(nameof(source));
    }

    /// <summary>The most cells asked of the source in a frame.</summary>
    public int MostLoadsAFrame { get; init; } = 16;

    /// <summary>The most cells being made at once: no more are asked for until some are ready.</summary>
    public int MostLoading { get; init; } = 64;

    /// <summary>How much finer and coarser than now a partition may be and still want a cell kept.</summary>
    public double Hysteresis { get; init; } = 1.25;

    /// <summary>Every cell asked of the source and not let go: made or being made.</summary>
    public IReadOnlyCollection<CellKey> Loaded => requested;

    /// <summary>The cells shown.</summary>
    public IReadOnlyCollection<CellKey> Shown => shown;

    /// <summary>Whether, after the last update, every cell chosen for the observers shows itself: nothing stands in.
    /// </summary>
    public bool IsComplete { get; private set; }

    /// <summary>One frame: the cells for <paramref name="observers"/> chosen, the next of them asked for, what is ready
    /// shown in their place, and what no one wants let go.</summary>
    public void Update(IReadOnlyList<StreamingObserver> observers)
    {
        ArgumentNullException.ThrowIfNull(observers);
        selected.Clear();
        partition.Select(observers, 1, selected);
        roots.Clear();
        partition.GetRoots(roots);
        ready.Clear();

        AskForNext(observers);
        ChooseShown();
        Show();
        LetGoUnwanted(observers);
    }

    /// <summary>Every cell let go, shown or not: the source holds none of them after.</summary>
    public void Clear()
    {
        foreach (var cell in shown)
            source.SetShown(cell, false);

        foreach (var cell in requested)
            source.Release(cell);

        shown.Clear();
        requested.Clear();
        overRequested.Clear();
        IsComplete = false;
    }

    private bool IsReady(CellKey cell)
    {
        if (!requested.Contains(cell))
            return false;

        if (!ready.TryGetValue(cell, out var isReady))
        {
            isReady = source.IsReady(cell);
            ready[cell] = isReady;
        }

        return isReady;
    }

    // The roots and chosen cells not asked for yet - the coarsest first, then those that look coarsest - while room is.
    private void AskForNext(IReadOnlyList<StreamingObserver> observers)
    {
        var loading = 0;
        foreach (var cell in requested)
        {
            if (!IsReady(cell))
                loading++;
        }

        var room = Math.Min(MostLoadsAFrame, MostLoading - loading);
        if (room <= 0)
            return;

        candidates.Clear();
        candidateSet.Clear();
        foreach (var cell in roots)
        {
            if (!requested.Contains(cell) && candidateSet.Add(cell))
                candidates.Add(cell);
        }

        foreach (var cell in selected)
        {
            if (!requested.Contains(cell) && candidateSet.Add(cell))
                candidates.Add(cell);
        }

        // Each one's error worked out once, not at every comparison.
        errors.Clear();
        foreach (var cell in candidates)
            errors[cell] = partition.ErrorOf(cell, observers);

        candidates.Sort((first, second) => first.Level != second.Level
            ? first.Level.CompareTo(second.Level)
            : errors[second].CompareTo(errors[first]));

        for (var index = 0; index < candidates.Count && index < room; index++)
        {
            var cell = candidates[index];
            requested.Add(cell);
            MarkOver(cell);
            source.Load(cell);
        }
    }

    // Each root shown as the chosen cells under it are, as far as they are ready.
    private void ChooseShown()
    {
        drawn.Clear();
        var complete = true;
        foreach (var cell in selected)
        {
            if (!IsReady(cell))
            {
                complete = false;
                break;
            }
        }

        foreach (var root in roots)
            ShowUnder(root);

        IsComplete = complete;
    }

    // A chosen cell shows itself once ready, else the cells made under it before, if they fill it; a cell cut for the
    // observers shows its children, or itself in their place while any of them cannot show. False when nothing ready
    // fills it.
    private bool ShowUnder(CellKey cell)
    {
        if (selected.Contains(cell))
        {
            if (IsReady(cell))
            {
                drawn.Add(cell);
                return true;
            }

            return FillWithMadeBefore(cell);
        }

        var mark = drawn.Count;
        var all = true;
        foreach (var child in ChildrenOf(cell))
        {
            if (!ShowUnder(child))
                all = false;
        }

        if (all)
            return true;

        drawn.RemoveRange(mark, drawn.Count - mark);
        if (!IsReady(cell))
            return false;

        drawn.Add(cell);
        return true;
    }

    // The cells under a chosen one made before - the observers having moved away - shown in its place, if together they
    // fill it.
    private bool FillWithMadeBefore(CellKey cell)
    {
        var children = ChildrenOf(cell);
        if (children.Count == 0)
            return false;

        var mark = drawn.Count;
        foreach (var child in children)
        {
            if (IsReady(child))
            {
                drawn.Add(child);
                continue;
            }

            if (!overRequested.Contains(child) || !FillWithMadeBefore(child))
            {
                drawn.RemoveRange(mark, drawn.Count - mark);
                return false;
            }
        }

        return true;
    }

    private List<CellKey> ChildrenOf(CellKey cell)
    {
        var children = new List<CellKey>(4);
        partition.GetChildren(cell, children);
        return children;
    }

    // What shows now told to the source: the newly shown first, then the newly hidden.
    private void Show()
    {
        showing.Clear();
        foreach (var cell in drawn)
            showing.Add(cell);

        foreach (var cell in showing)
        {
            if (shown.Add(cell))
                source.SetShown(cell, true);
        }

        released.Clear();
        foreach (var cell in shown)
        {
            if (!showing.Contains(cell))
                released.Add(cell);
        }

        foreach (var cell in released)
        {
            shown.Remove(cell);
            source.SetShown(cell, false);
        }
    }

    // Every cell asked for that is neither shown, chosen, a root, nor wanted by a partition a little finer or coarser,
    // let go.
    private void LetGoUnwanted(IReadOnlyList<StreamingObserver> observers)
    {
        kept.Clear();
        kept.UnionWith(selected);
        kept.UnionWith(roots);
        kept.UnionWith(shown);
        partition.Select(observers, Hysteresis, kept);
        partition.Select(observers, 1 / Hysteresis, kept);

        released.Clear();
        foreach (var cell in requested)
        {
            if (!kept.Contains(cell))
                released.Add(cell);
        }

        if (released.Count == 0)
            return;

        foreach (var cell in released)
        {
            requested.Remove(cell);
            source.Release(cell);
        }

        overRequested.Clear();
        foreach (var cell in requested)
            MarkOver(cell);
    }

    // The cells over a cell asked for: where cells made before may be found.
    private void MarkOver(CellKey cell)
    {
        while (partition.TryGetParent(cell, out cell) && overRequested.Add(cell))
        {
        }
    }
}
