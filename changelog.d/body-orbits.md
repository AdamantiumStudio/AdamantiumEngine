### Added

- `Camera.Carry`: takes a free camera along with a thing that moves and turns, its flights and turns under way too - the
  thing is seen through it as it was.
- `ScreenSpace.UnitsPerPoint` is public: how big a point of the screen is at a place in the world, for a tool of one's own
  to draw at a steady size.
- `Camera.Destination`: where its flight ends, or where it is while it makes none. `Camera.FindFocused`: what
  `JumpToObject` sent it to, while it has that in its focus.
- `IPlacesEntity`: a component that stands or turns its entity by numbers of its own. `EditedState` holds them with the
  transform, so a gesture undone gives them back; the Rotate tool has them follow the turn it gives.
- `SceneCapture.Capture` takes where entities stand instead of where they are now, to write a scene without moving it.
- `SceneEnvironment.Time` and `TimeSpeed`: what time it is in a scene and how fast it goes, saved with the scene. The
  engine leaves the time as it is; what has things go by the time makes it go.

### Changed

- `SceneSnapshot` and `RecordedChanges` put the scene's `Environment` back with its entities: the time, exposure and
  glow a game changed go back when it stops.

### Fixed

- Several entities moved together keep turning if something turns them: each frame of the drag set their rotation back.
- A click on a handle of a tool no longer holds still an entity that moves by itself, nor is it a step to undo: the drag
  begins once the pointer moves.
