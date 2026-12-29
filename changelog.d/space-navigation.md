### Added

- `Camera.SurfaceDistance` and `Camera.TellSurface`: the world's modules tell the camera how far the nearest surface is
  (a planet's ground, a star's), and the wheel over nothing and the movement keys go by it, so the camera crosses space
  as it crosses a room.

### Changed

- A jump to an object flies round it with its distance shrinking by the same share each moment: from far out the body
  grows all the way instead of appearing at the end.
