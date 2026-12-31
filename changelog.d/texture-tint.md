### Added

- `Material.IsTextureTinted`: a material's color multiplies its texture's, so that surfaces of different colors share one
  texture and are drawn by one instanced call.

### Fixed

- With the edges smoothed by the frames before (`AntiAliasing.Temporal`), what is put in place of another thing no longer
  shows that one through it for the next second; nor does what was behind a thing that is taken away.
