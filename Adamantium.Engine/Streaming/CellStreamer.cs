using System;
using System.Collections.Generic;

namespace Adamantium.Engine.Streaming;

/// <summary>Keeps a <see cref="ICellSource"/>'s cells made around observers, a frame at a time
/// (<see cref="Update"/>): the cells a <see cref="ISpacePartition"/> chooses for them - cut further where one is
/// beside a cell more than a level finer - are made, and the cells over them - the roots first, then those without
/// which what looks coarsest cannot show finer - a few a frame; each shows once made, a parent standing in for children
/// still being made and children made before for a parent - and no cell beside one more than a level coarser, whose
/// edges could not meet; the rest are let go once even a partition a little finer or coarser
/// (<see cref="Hysteresis"/>) would not want them, so nothing flickers on a border. Only what is wanted is held.
/// </summary>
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
    // What is not let go, and the cells a partition a little finer or coarser would choose.
    private readonly HashSet<CellKey> retained = new();
    private readonly HashSet<CellKey> nearbyLevels = new();
    private readonly HashSet<CellKey> showing = new();
    private readonly List<CellKey> drawn = [];
    // The drawn cells while each gives way to an ancestor that meets its neighbors, those given way, and a cell's
    // neighbors.
    private readonly HashSet<CellKey> drawnCells = new();
    private readonly List<CellKey> givenWay = [];
    private readonly List<CellKey> neighbors = [];
    private readonly List<CellKey> roots = [];
    private readonly List<CellKey> cutFinestFirst = [];
    private readonly Dictionary<CellKey, double> errorHeldUpBy = new();
    private readonly List<(CellKey Cell, (double Error, int Level) Order)> candidates = [];
    private readonly PriorityQueue<CellKey, (double Error, int Level)> next = new();
    private readonly List<CellKey> released = [];
    private readonly Dictionary<CellKey, bool> ready = new();
    // Lists of children, lent out while a cell's are walked, so a frame allocates none.
    private readonly Stack<List<CellKey>> spareChildren = new();
    private int mostLoadsAFrame = 16;
    private int mostLoading = 64;
    private double hysteresis = 1.25;
    private int updatesBetweenReleases = 1;
    private int updatesSinceRelease;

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

    /// <summary>How much finer and coarser than now a partition may be and still want a cell to stay: one, or more.</summary>
    public double Hysteresis
    {
        get => hysteresis;
        init
        {
            if (!double.IsFinite(value) || value < 1)
                throw new ArgumentOutOfRangeException(nameof(value), value, "A cell stays at least as far as it is wanted.");

            hysteresis = value;
        }
    }

    public int UpdatesBetweenReleases
    {
        get => updatesBetweenReleases;
        init
        {
            // More than one where the observers never stand still: choosing the cells a little finer and coarser costs.
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            updatesBetweenReleases = value;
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
        MeetNeighbors();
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
    // beside one more than a level finer is cut too, and its neighbors looked at again. What its distance leaves whole -
    // flat ground beside a mountain, what is beyond a horizon - is cut where it meets what is not.
    private void Balance(HashSet<CellKey> cells)
    {
        foreach (var cell in cells)
            unbalanced.Push(cell);

        while (unbalanced.Count > 0)
        {
            var cell = unbalanced.Pop();
            if (!cells.Contains(cell) || !HasFinerNeighbor(cells, cell))
                continue;

            cells.Remove(cell);
            var children = LendChildren(cell);
            foreach (var child in children)
            {
                cells.Add(child);
                unbalanced.Push(child);
            }

            GiveBack(children);

            // Its coarser neighbors may now be beside what is two levels finer.
            neighbors.Clear();
            partition.GetNeighbors(cell, neighbors);
            foreach (var neighbor in neighbors)
            {
                if (FindCovering(cells, neighbor) is { } over)
                    unbalanced.Push(over);
            }
        }
    }

    // Whether a cell finer than the next level touches one of the cell's sides: a neighbor of one of its children is cut
    // further. None for the finest, which has no children, nor where each neighbor of its own level is chosen or inside
    // one that is - most cells.
    private bool HasFinerNeighbor(HashSet<CellKey> cells, CellKey cell)
    {
        neighbors.Clear();
        partition.GetNeighbors(cell, neighbors);
        var anyCut = false;
        foreach (var neighbor in neighbors)
        {
            if (FindCovering(cells, neighbor) == null)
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
            neighbors.Clear();
            partition.GetNeighbors(child, neighbors);
            foreach (var neighbor in neighbors)
            {
                if (FindCovering(cells, neighbor) == null)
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
    private CellKey? FindCovering(HashSet<CellKey> cells, CellKey cell)
    {
        while (true)
        {
            if (cells.Contains(cell))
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
                candidates.Add((cell, (0, cell.Level)));
        }

        if (candidates.Count == 0)
            return;

        WeighWhatIsHeldUp(observers);
        for (var index = 0; index < candidates.Count; index++)
        {
            var cell = candidates[index].Cell;
            var error = partition.TryGetParent(cell, out var parent) ? errorHeldUpBy[parent] : double.PositiveInfinity;
            candidates[index] = (cell, (-error, cell.Level));
        }

        // Only the first few are taken: the rest are never put in order.
        next.Clear();
        next.EnqueueRange(candidates);
        while (room-- > 0 && next.TryDequeue(out var cell, out _))
        {
            requested.Add(cell);
            MarkOver(cell);
            source.Load(cell);
        }
    }

    private void WeighWhatIsHeldUp(IReadOnlyList<StreamingObserver> observers)
    {
        cutFinestFirst.Clear();
        errorHeldUpBy.Clear();
        foreach (var cell in wanted)
        {
            if (partition.TryGetParent(cell, out var parent) && !errorHeldUpBy.ContainsKey(parent))
            {
                errorHeldUpBy.Add(parent, partition.ErrorOf(parent, observers));
                cutFinestFirst.Add(parent);
            }
        }

        cutFinestFirst.Sort(static (one, other) => other.Level.CompareTo(one.Level));
        // Children show with all their siblings only, beside cells a level coarser at the most.
        foreach (var cell in cutFinestFirst)
        {
            var error = errorHeldUpBy[cell];
            HoldUp(cell, error);
            neighbors.Clear();
            partition.GetNeighbors(cell, neighbors);
            foreach (var neighbor in neighbors)
                HoldUp(neighbor, error);
        }
    }

    private void HoldUp(CellKey cell, double error)
    {
        if (partition.TryGetParent(cell, out var parent) && errorHeldUpBy.TryGetValue(parent, out var known)
            && known < error)
            errorHeldUpBy[parent] = error;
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

    // A finer cell's edge can lie on its coarser neighbor's only a level apart - moved all the way into the next level
    // there. Beside one more than a level coarser - cells made before standing in, or a parent
    // for children still being made - the finer gives way to its ancestor a level finer than that, once it is made;
    // again until no two side by side are more than a level apart.
    private void MeetNeighbors()
    {
        drawnCells.Clear();
        foreach (var cell in drawn)
            drawnCells.Add(cell);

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

    // The made ancestor a drawn cell gives way to, beside a drawn neighbor more than a level coarser: the one a level
    // finer than the neighbor. None where every neighbor is a level apart at the most, or that ancestor is not made.
    private CellKey? MeetingAncestorOf(CellKey cell)
    {
        neighbors.Clear();
        partition.GetNeighbors(cell, neighbors);
        foreach (var neighbor in neighbors)
        {
            if (DrawnOver(neighbor) is not { } coarser || coarser.Level >= cell.Level)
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

    // One by one: UnionWith gives an empty set new arrays as large as the other's, each frame.
    private static void AddAll(HashSet<CellKey> cells, HashSet<CellKey> into)
    {
        foreach (var cell in cells)
            into.Add(cell);
    }

    // The cells a partition of the detail would choose, cut to meet as the selected ones are, not to be let go.
    private void RetainNearbyLevels(IReadOnlyList<StreamingObserver> observers, double detail)
    {
        nearbyLevels.Clear();
        partition.Select(observers, detail, nearbyLevels);
        Balance(nearbyLevels);
        AddAll(nearbyLevels, retained);
    }

    // Every cell asked for that is neither shown, wanted, nor wanted by a partition a little finer or coarser, let go.
    private void LetGoUnwanted(IReadOnlyList<StreamingObserver> observers)
    {
        // Every cell held is wanted or shown, as while the observers stand still: nothing a partition a little finer or
        // coarser would have a say in.
        var anyUnwanted = false;
        foreach (var cell in requested)
        {
            if (wanted.Contains(cell) || shown.Contains(cell))
                continue;

            anyUnwanted = true;
            break;
        }

        if (!anyUnwanted || ++updatesSinceRelease < updatesBetweenReleases)
            return;

        updatesSinceRelease = 0;
        retained.Clear();
        AddAll(wanted, retained);
        AddAll(shown, retained);
        RetainNearbyLevels(observers, Hysteresis);
        RetainNearbyLevels(observers, 1 / Hysteresis);

        released.Clear();
        foreach (var cell in requested)
        {
            if (!retained.Contains(cell))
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
