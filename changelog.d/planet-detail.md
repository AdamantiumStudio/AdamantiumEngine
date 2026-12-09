### Added

- `Material.GroundColoring` (`GroundColoring`) and `Material.GroundCenter`: a generated ground colours itself pixel by
  pixel - grass to earth by height, sand along the sea, rock where steep, snow where it lies - and lays its
  `SurfaceLayers` by the same shares, from its height in its object-space normal map's alpha and its normal's slope from
  its up: away from its ball's centre, or -Y for a flat ground. No colour or layer-weights map is needed, and the
  colouring is as sharp as the normal map, not a map of its own blurred.
