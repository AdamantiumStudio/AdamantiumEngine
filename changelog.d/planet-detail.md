### Added

- `Material.GroundColoring` (`GroundColoring`) and `Material.GroundCenter`: a generated ground colours itself pixel by
  pixel - grass to earth by height, sand along the sea, rock where steep, snow where it lies - and lays its
  `SurfaceLayers` by the same shares, from its height in its object-space normal map's alpha and its normal's slope from
  its up: away from its ball's centre, or -Y for a flat ground. No colour or layer-weights map is needed, and the
  colouring is as sharp as the normal map, not a map of its own blurred.
- `GroundColoring.DetailWavelength`, `DetailHeight` and `DetailOctaves`: finer relief than a generated ground's mesh and
  maps hold, worked out pixel by pixel and bending only its normal. Up to four octaves of noise, each a third the size
  of the one before and as steep, are laid from the ball's centre (`Material.GroundCenter`, now in double) or a flat
  ground's place, so the relief runs on from piece to piece with no seam however far out. An octave fades out before a
  pixel spans it, so it never shimmers.
- `MeshData.FinerEdges`: the edges of a morphing mesh beside finer pieces, whose vertices stay where they are however
  far from the eye - the finer pieces' edges, moved all the way into its level (`CoarserEdges`), lie on it.
- `QuadTreePartition.ReachOf`: how far apart two points of a cell of a level may be - across its square and as high as
  the level's content was known to reach - so a piece can start morphing past where finer pieces beside it stand.

### Changed

- `SurfaceLayers` no longer fade out with distance, and the `fadeDistance` argument and `FadeDistance` are gone. Each
  tile is read at scales eight times apart - its own size, 8, 64 times and on, to some eight thousand kilometres a tile
  for a 4 m one - at the one whose texels the pixel spans about two of and the next coarser, blended by how near the
  pixel's own scale each is, with the one past that in soft patches: a ground keeps its grain, bumps and patches from
  your feet to orbit, and its layers never repeat. Only the three finest scales bend the normal.
- Forward+ draws the opaque meshes nearest first - those as near in the order they were met - so the depth test turns
  away what they hide before it is shaded: a planet's ground seen from a couple of metres took 25 ms of the graphics
  card, now about 11, with the same picture. Those that test no depth or write none are drawn after the others, in the
  order they were met.

### Fixed

- Surface layers run on with no seam between pieces of one parent wherever they stand: the hexes they are laid by are
  now counted from the parent's origin in double (`LayerOrigin`), not from each piece's own place in a tile, which
  shifted the hexes from one piece to the next.
