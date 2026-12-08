### Added

- `ISpacePartition.GetNeighbours`: the cells of a cell's level that share a side with it - across a face's edge too.
  `QuadTreePartition` gives up to four, fewer at the square's edge.
- `MeshData.CoarserEdges`: which of a morphing mesh's edges meet a coarser neighbour, as bits. A vertex marked as on one
  of them - the second half of its third texture coordinate - morphs all the way into the coarser level however near
  the eye, so a piece's edge lies on its coarser neighbour's even where that neighbour stands in for pieces still being
  made.

### Changed

- `CellStreamer` draws no cell beside one more than a level coarser: the finer gives way to its made ancestor a level
  finer than its neighbour. With `MeshData.CoarserEdges`, a ground drawn in pieces shows no cracks while finer pieces
  are made, and needs nothing hung under its edges to hide them.
