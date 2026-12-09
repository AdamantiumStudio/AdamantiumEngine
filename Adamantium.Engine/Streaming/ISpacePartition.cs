using System.Collections.Generic;

namespace Adamantium.Engine.Streaming;

/// <summary>How a space is cut into cells around its observers: a cell is made finer - cut into its children - while it
/// would look too coarse to an observer. The cells chosen fill the space once over: none overlaps another.</summary>
public interface ISpacePartition
{
    /// <summary>Adds the cells the space starts from, the coarsest, to <paramref name="roots"/>.</summary>
    void GetRoots(ICollection<CellKey> roots);

    /// <summary>The cell <paramref name="cell"/> is one of the children of; false for a root.</summary>
    bool TryGetParent(CellKey cell, out CellKey parent);

    /// <summary>Adds the cells <paramref name="cell"/> is cut into to <paramref name="children"/>; none for the finest.
    /// </summary>
    void GetChildren(CellKey cell, ICollection<CellKey> children);

    /// <summary>Adds the cells of <paramref name="cell"/>'s level that share a side with it - across a face's edge too -
    /// to <paramref name="neighbours"/>; fewer than four at the space's edge.</summary>
    void GetNeighbours(CellKey cell, ICollection<CellKey> neighbours);

    /// <summary>Adds the cells to show for <paramref name="observers"/> to <paramref name="selected"/>: from each root,
    /// each cell fine enough for every observer, its children chosen in its place otherwise. A
    /// <paramref name="detail"/> above one makes cells finer farther away, below one nearer.</summary>
    void Select(IReadOnlyList<StreamingObserver> observers, double detail, ICollection<CellKey> selected);

    /// <summary>How coarse <paramref name="cell"/> looks to the nearest of <paramref name="observers"/>: its size over its
    /// distance - the larger, the sooner it is wanted.</summary>
    double ErrorOf(CellKey cell, IReadOnlyList<StreamingObserver> observers);
}
