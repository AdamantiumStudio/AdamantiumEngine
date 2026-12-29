### Added

- A camera can be told of a level it sees only so far under, as under water (`Camera.TellSightUnder`):
  `Camera.SightDistance` goes by where the camera stands as it is read, so a camera gone under the level is bounded at
  once, not a frame or two later.

### Fixed

- The movement keys go no faster than the camera's sight lets: a share of the way to the nearest surface, the speed grew
  without end for a camera sinking under water away from it.
