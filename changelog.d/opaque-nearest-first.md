### Added

- `QuadTreePartition.ReachOf`: how far apart two points of a cell of a level may be - across its square and as high as
  the level's content was known to reach - so a piece can start morphing past where finer pieces beside it stand.

### Changed

- Forward+ draws the opaque meshes nearest first - those as near in the order they were met - so the depth test turns
  away what they hide before it is shaded: a planet's ground seen from a couple of metres took 25 ms of the graphics
  card, now about 11, with the same picture. Those that test no depth or write none are drawn after the others, in the
  order they were met.
