### Added

- `ISpacePartition.GetNeighbours`: the cells of a cell's level that share a side with it - across a face's edge too.
  `QuadTreePartition` gives up to four, fewer at the square's edge.
- `MeshData.CoarserEdges`: which of a morphing mesh's edges meet a coarser neighbour, as bits. A vertex marked as on one
  of them - the second half of its third texture coordinate - morphs all the way into the coarser level however near
  the eye, so a piece's edge lies on its coarser neighbour's even where that neighbour stands in for pieces still being
  made.
- `Material.TextureEdge` (`TextureEdge.Repeat`, `TextureEdge.Clamp`): how a material's texture and maps are read past
  their edges. A piece of a generated ground clamps them: past its edge lies its neighbour, not its own far side.

### Changed

- `CellStreamer` draws no cell beside one more than a level coarser: the finer gives way to its made ancestor a level
  finer than its neighbour. With `MeshData.CoarserEdges`, a ground drawn in pieces shows no cracks while finer pieces
  are made, and needs nothing hung under its edges to hide them.
- `CellStreamer` cuts the partition's chosen cells further where one is beside a cell more than a level finer, so cells
  side by side are a level apart at the most whatever the partition chose. Flat ground beside a mountain - which
  `QuadTreePartition` leaves many levels coarser than the mountain's cells by the observer - is cut to meet them, so
  the detail under the observer is no longer given up to a coarse ancestor. The cells a partition a little finer or
  coarser would choose (`Hysteresis`) are cut the same way, so those cut to meet are kept across a border too.
- `Camera.Zenith` never turns the camera itself: a new zenith only says which way is up for turning by hand and for
  `Level`. Near a planet a camera looks on as it looked, from whichever side it came.
- A camera moved into its `Camera.Ground` stays where it stood, as against a wall: it no longer slides along the ground
  or climbs it - a wheel's push with inertia into the ground took it sideways. Where it stood under ground risen since,
  it is lifted straight up from there.
- Surface layers read their tiles in hexes (hex tiling, Mikkelsen 2022), each hex turned and shifted its own way and
  the nearest three blended: the tiles' grid no longer repeats across the ground as a pattern.

### Fixed

- `Camera.Level` stands the camera exactly upright: it stopped about a tenth of a degree short, and did nothing to a
  camera leaning less than that.
- A material clamped to its edges no longer shows a thin line of its far edge's colour along its own: read at a
  coarser level - from afar, or morphing into its coarser level - a repeating texture's edge texels blended in the
  opposite edge's.
