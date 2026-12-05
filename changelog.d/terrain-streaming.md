### Added

- Streaming core (`Adamantium.Engine.Streaming`): a space cut into cells around observers (`ISpacePartition`,
  `CellKey`, `StreamingObserver`), a tree of squares on the X-Z plane (`QuadTreePartition`) whose cells are cut while
  an observer is nearer than a share of their width, and `CellStreamer`, which keeps an `ICellSource`'s cells made: the
  chosen cells and the cells over them, the coarsest first and a few a frame; a made parent standing in for children
  still being made, children made before for a parent; cells let go once even a partition a little finer or coarser
  would not want them. Only the cells wanted are held.
