### Added

- `ISpacePartition.GetNeighbours`: the cells of a cell's level that share a side with it - across a face's edge too.
  `QuadTreePartition` gives up to four, fewer at the square's edge.
- `Material.TextureEdge` (`TextureEdge.Repeat`, `TextureEdge.Clamp`): how a material's texture and maps are read past
  their edges. A piece of a generated ground clamps them: past its edge lies its neighbour, not its own far side.

### Changed

- `CellStreamer` draws no cell beside one more than a level coarser: the finer gives way to its made ancestor a level
  finer than its neighbour, so a ground drawn in pieces can meet with no cracks while finer pieces are made.
- `CellStreamer` cuts the partition's chosen cells further where one is beside a cell more than a level finer, so cells
  side by side are a level apart at the most whatever the partition chose. Flat ground beside a mountain - which
  `QuadTreePartition` leaves many levels coarser than the mountain's cells by the observer - is cut to meet them, so
  the detail under the observer is no longer given up to a coarse ancestor. The cells a partition a little finer or
  coarser would choose (`Hysteresis`) are cut the same way, so those cut to meet are kept across a border too.
- `Camera.Zenith` never turns the camera itself: a new zenith only says which way is up for turning by hand and for
  `Level`. Near a planet a camera looks on as it looked, from whichever side it came.
- A camera moved into its `Camera.Ground` slides along it: it is lifted straight up onto the ground and keeps what of
  the move goes along it, instead of stopping at every rise of the ground it skims.

### Fixed

- `Camera.Level` stands the camera exactly upright: it stopped about a tenth of a degree short, and did nothing to a
  camera leaning less than that.
- A material clamped to its edges no longer shows a thin line of its far edge's colour along its own: read at a
  coarser level, from afar, a repeating texture's edge texels blended in the
  opposite edge's.
