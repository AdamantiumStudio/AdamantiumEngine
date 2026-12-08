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
- `CellStreamer` cuts the partition's chosen cells further where one is beside a cell more than a level finer, so cells
  side by side are a level apart at the most whatever the partition chose. Flat ground beside a mountain - which
  `QuadTreePartition` leaves many levels coarser than the mountain's cells by the observer - is cut to meet them, so
  the detail under the observer is no longer given up to a coarse ancestor. The cells a partition a little finer or
  coarser would choose (`Hysteresis`) are cut the same way, so those cut to meet are kept across a border too.
