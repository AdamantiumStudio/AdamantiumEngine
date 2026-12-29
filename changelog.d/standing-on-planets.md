### Added

- `Quaternion.CreateBetween(from, to)`: the shortest rotation that turns one direction to another, for any floating
  point type; about half a turn for opposite ones.
- `IPhysicsService.FollowGravitySources()`: stands what the physics moves by the gravity sources that were moved ahead
  of its update, so nothing in the rest of the frame sees a body a frame's way behind its ground.
- `PlacementTool.Turn` and `PlacementTool.UprightTurn`: what is placed on a gravity source stands upright there, its up
  away from the middle of the source. The ghost is drawn so.

### Changed

- **Breaking:** `PlacementTool.RestOn` takes the turn the object stands by: `RestOn(point, lowest, turn)`.

### Removed

- **Breaking:** `Handles.RotationBetween`: `Quaternion.CreateBetween` in its place.

### Fixed

- A camera hung on an entity that a gravity source carries - one locked behind a car on a planet that flies and turns -
  stays where it was behind it: `Camera.Carry` takes along what it remembers of the world, its steadied view and its
  flights, and it shook by the planet's way in a frame.
- A body set by hand in the frame its gravity source moved is where it was set, on the source: it was left a frame's
  way behind.
