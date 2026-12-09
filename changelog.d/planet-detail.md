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
