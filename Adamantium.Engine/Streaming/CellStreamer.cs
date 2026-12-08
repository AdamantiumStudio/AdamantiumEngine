using System;
using System.Collections.Generic;

namespace Adamantium.Engine.Streaming;

/// <summary>Keeps a <see cref="ICellSource"/>'s cells made around observers, a frame at a time
/// (<see cref="Update"/>): the cells a <see cref="ISpacePartition"/> chooses for them - cut further where one is beside a
/// cell more than a level finer - are made, and the cells over them -
/// the roots first, then those that look coarsest - a few a frame; each shows once made, a parent standing in for
/// children still being made and children made before for a parent - and no cell beside one more than a level coarser,
/// whose edges could not meet; the rest are let go once even a partition a little
/// finer or coarser (<see cref="Hysteresis"/>) would not want them, so nothing flickers on a border. Only what is wanted
/// is held.</summary>
public sealed class CellStreamer
{
    private readonly ISpacePartition partition;
    private readonly ICellSource source;
    // Every cell asked of the source and not let go - made or being made - and the cells over them.
    private readonly HashSet<CellKey> requested = new();
    private readonly HashSet<CellKey> overRequested = new();
    private readonly HashSet<CellKey> shown = new();
    // The cells chosen for the observers, then cut until those side by side are a level apart at the most, and those
    // still to look at while cutting.
    private readonly HashSet<CellKey> selected = new();
    private readonly Stack<CellKey> unbalanced = new();
    // The chosen cells and every cell over them: what stands in while finer cells are made.
    private readonly HashSet<CellKey> wanted = new();
    // What is kept, and the cells a partition a little finer or coarser would choose.
    private readonly HashSet<CellKey> kept = new();
    private readonly HashSet<CellKey> nearlyChosen = new();
    private readonly HashSet<CellKey> showing = new();
    private readonly List<CellKey> drawn = [];
    // The drawn cells while each gives way to an ancestor that meets its neighbours, those given way, and a cell's
    // neighbours.
    private readonly HashSet<CellKey> drawnCells = new();
    private readonly List<CellKey> givenWay = [];
    private readonly List<CellKey> neighbours = [];
    private readonly List<CellKey> roots = [];
    private readonly List<CellKey> candidates = [];
    private readonly List<CellKey> released = [];
    private readonly Dictionary<CellKey, bool> ready = new();
    private readonly Dictionary<CellKey, double> errors = new();
    // Lists of children, lent out while a cell's are walked, so a frame allocates none.
    private readonly Stack<List<CellKey>> spareChildren = new();
    private int mostLoadsAFrame = 16;
    private int mostLoading = 64;
    private double hysteresis = 1.25;

    /// <summary>A streamer of <paramref name="source"/>'s cells over <paramref name="partition"/>, none made yet.
    /// </summary>
    public CellStreamer(ISpacePartition partition, ICellSource source)
    {
        this.partition = partition ?? throw new ArgumentNullException(nameof(partition));
        this.source = source ?? throw new ArgumentNullException(nameof(source));
    }

    /// <summary>The most cells asked of the source in a frame: one at least.</summary>
    public int MostLoadsAFrame
    {
        get => mostLoadsAFrame;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            mostLoadsAFrame = value;
        }
    }

    /// <summary>The most cells being made at once - no more are asked for until some are ready: one at least.</summary>
    public int MostLoading
    {
        get => mostLoading;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            mostLoading = value;
        }
    }

    /// <summary>How much finer and coarser than now a partition may be and still want a cell kept: one, or more.</summary>
    public double Hysteresis
    {
        get => hysteresis;
        init
        {
            if (!double.IsFinite(value) || value < 1)
                throw new ArgumentOutOfRangeException(nameof(value), value, "A cell is kept at least as far as it is wanted.");

            hysteresis = value;
        }
    }

    /// <summary>Every cell asked of the source and not let go: made or being made.</summary>
    public IReadOnlyCollection<CellKey> Loaded => requested;

    /// <summary>The cells shown.</summary>
    public IReadOnlyCollection<CellKey> Shown => shown;

    /// <summary>Whether, after the last update, every cell chosen for the observers shows itself: nothing stands in.
    /// </summary>
    public bool IsComplete { get; private set; }

    /// <summary>Whether, after the last update, the whole space shows: each place by a chosen cell, or a cell standing in
    /// for it.</summary>
    public bool IsCovered { get; private set; }

    /// <summary>One frame: the cells for <paramref name="observers"/> chosen, the next of them asked for, what is ready
    /// shown in their place, and what no one wants let go.</summary>
    public void Update(IReadOnlyList<StreamingObserver> observers)
    {
        ArgumentNullException.ThrowIfNull(observers);
        selected.Clear();
        partition.Select(observers, 1, selected);
        Balance(selected);
        roots.Clear();
        partition.GetRoots(roots);
        ready.Clear();
        Want();

        AskForNext(observers);
        ChooseShown();
        MeetNeighbours();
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
        IsCovered = false;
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

    // Cells chosen side by side a level apart at the most - a finer cell's edge meets a coarser one's only then: a cell
    // beside one more than a level finer is cut too, and its neighbours looked at again. What its distance leaves whole -
    // flat ground beside a mountain, what is beyond a horizon - is cut where it meets what is not.
    private void Balance(HashSet<CellKey> chosen)
    {
        foreach (var cell in chosen)
            unbalanced.Push(cell);

        while (unbalanced.Count > 0)
        {
            var cell = unbalanced.Pop();
            if (!chosen.Contains(cell) || !HasFinerNeighbour(chosen, cell))
                continue;

            chosen.Remove(cell);
            var children = LendChildren(cell);
            foreach (var child in children)
            {
                chosen.Add(child);
                unbalanced.Push(child);
            }

            GiveBack(children);

            // Its coarser neighbours may now be beside what is two levels finer.
            neighbours.Clear();
            partition.GetNeighbours(cell, neighbours);
            foreach (var neighbour in neighbours)
            {
                if (ChosenOver(chosen, neighbour) is { } over)
                    unbalanced.Push(over);
            }
        }
    }

    // Whether a cell finer than the next level touches one of the cell's sides: a neighbour of one of its children is cut
    // further. None for the finest, which has no children, nor where each neighbour of its own level is chosen or inside
    // one that is - most cells.
    private bool HasFinerNeighbour(HashSet<CellKey> chosen, CellKey cell)
    {
        neighbours.Clear();
        partition.GetNeighbours(cell, neighbours);
        var anyCut = false;
        foreach (var neighbour in neighbours)
        {
            if (ChosenOver(chosen, neighbour) == null)
            {
                anyCut = true;
                break;
            }
        }

        if (!anyCut)
            return false;

        var children = LendChildren(cell);
        var finer = false;
        foreach (var child in children)
        {
            neighbours.Clear();
            partition.GetNeighbours(child, neighbours);
            foreach (var neighbour in neighbours)
            {
                if (ChosenOver(chosen, neighbour) == null)
                {
                    finer = true;
                    break;
                }
            }

            if (finer)
                break;
        }

        GiveBack(children);
        return finer;
    }

    // The chosen cell that is the cell or holds it; none where it is cut finer.
    private CellKey? ChosenOver(HashSet<CellKey> chosen, CellKey cell)
    {
        while (true)
        {
            if (chosen.Contains(cell))
                return cell;

            if (!partition.TryGetParent(cell, out cell))
                return null;
        }
    }

    // The roots, the chosen cells and every cell over them.
    private void Want()
    {
        wanted.Clear();
        foreach (var cell in roots)
            wanted.Add(cell);

        foreach (var cell in selected)
        {
            var over = cell;
            while (wanted.Add(over) && partition.TryGetParent(over, out over))
            {
            }
        }
    }

    // The wanted cells not asked for yet - the roots, which cover the whole space, then those that look coarsest, the
    // coarser of two that look alike - while room is. A cell looks coarser than the finer ones under it, so a parent still
    // comes before its children; but the cells under an observer come before the coarse ones far off, which would hold
    // them up level by level.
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
        foreach (var cell in wanted)
        {
            if (!requested.Contains(cell))
                candidates.Add(cell);
        }

        // Each one's error worked out once, not at every comparison.
        errors.Clear();
        foreach (var cell in candidates)
            errors[cell] = partition.ErrorOf(cell, observers);

        candidates.Sort((first, second) =>
        {
            var firstIsRoot = !partition.TryGetParent(first, out _);
            var secondIsRoot = !partition.TryGetParent(second, out _);
            if (firstIsRoot != secondIsRoot)
                return firstIsRoot ? -1 : 1;

            return errors[first] != errors[second]
                ? errors[second].CompareTo(errors[first])
                : first.Level.CompareTo(second.Level);
        });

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

        var covered = true;
        foreach (var root in roots)
        {
            if (!ShowUnder(root))
                covered = false;
        }

        IsComplete = complete;
        IsCovered = covered;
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
        var children = LendChildren(cell);
        foreach (var child in children)
        {
            if (!ShowUnder(child))
                all = false;
        }

        GiveBack(children);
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
        var children = LendChildren(cell);
        var filled = children.Count > 0;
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
                filled = false;
                break;
            }
        }

        GiveBack(children);
        return filled;
    }

    // A finer cell's edge can lie on its coarser neighbour's only a level apart - moved all the way into the next level
    // there (MeshData.CoarserEdges). Beside one more than a level coarser - cells made before standing in, or a parent
    // for children still being made - the finer gives way to its ancestor a level finer than that, once it is made;
    // again until no two side by side are more than a level apart.
    private void MeetNeighbours()
    {
        drawnCells.Clear();
        drawnCells.UnionWith(drawn);
        var gaveWay = false;
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var cell in drawnCells)
            {
                if (MeetingAncestorOf(cell) is not { } ancestor)
                    continue;

                givenWay.Clear();
                foreach (var under in drawnCells)
                {
                    if (IsUnder(under, ancestor))
                        givenWay.Add(under);
                }

                drawnCells.ExceptWith(givenWay);
                drawnCells.Add(ancestor);
                changed = true;
                gaveWay = true;
                break;
            }
        }

        if (!gaveWay)
            return;

        drawn.Clear();
        drawn.AddRange(drawnCells);
    }

    // The made ancestor a drawn cell gives way to, beside a drawn neighbour more than a level coarser: the one a level
    // finer than the neighbour. None where every neighbour is a level apart at the most, or that ancestor is not made.
    private CellKey? MeetingAncestorOf(CellKey cell)
    {
        neighbours.Clear();
        partition.GetNeighbours(cell, neighbours);
        foreach (var neighbour in neighbours)
        {
            if (DrawnOver(neighbour) is not { } coarser || coarser.Level >= cell.Level)
                continue;

            var meetsAt = coarser.Level + 1;
            if (cell.Level <= meetsAt)
                continue;

            var ancestor = cell;
            while (ancestor.Level > meetsAt && partition.TryGetParent(ancestor, out ancestor))
            {
            }

            if (ancestor.Level == meetsAt && IsReady(ancestor))
                return ancestor;
        }

        return null;
    }

    // The drawn cell that is the cell or holds it; none where it is drawn finer.
    private CellKey? DrawnOver(CellKey cell)
    {
        while (true)
        {
            if (drawnCells.Contains(cell))
                return cell;

            if (!partition.TryGetParent(cell, out cell))
                return null;
        }
    }

    private bool IsUnder(CellKey cell, CellKey over)
    {
        while (cell.Level > over.Level && partition.TryGetParent(cell, out cell))
        {
        }

        return cell == over;
    }

    private List<CellKey> LendChildren(CellKey cell)
    {
        var children = spareChildren.Count > 0 ? spareChildren.Pop() : new List<CellKey>(4);
        partition.GetChildren(cell, children);
        return children;
    }

    private void GiveBack(List<CellKey> children)
    {
        children.Clear();
        spareChildren.Push(children);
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

    // The cells a partition of the detail would choose, cut to meet as the chosen ones are, kept.
    private void KeepChosen(IReadOnlyList<StreamingObserver> observers, double detail)
    {
        nearlyChosen.Clear();
        partition.Select(observers, detail, nearlyChosen);
        Balance(nearlyChosen);
        kept.UnionWith(nearlyChosen);
    }

    // Every cell asked for that is neither shown, wanted, nor wanted by a partition a little finer or coarser, let go.
    private void LetGoUnwanted(IReadOnlyList<StreamingObserver> observers)
    {
        kept.Clear();
        kept.UnionWith(wanted);
        kept.UnionWith(shown);
        KeepChosen(observers, Hysteresis);
        KeepChosen(observers, 1 / Hysteresis);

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
