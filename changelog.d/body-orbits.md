### Added

- `Camera.Carry`: takes a free camera along with a thing that moves and turns, its flights and turns under way too - the
  thing is seen through it as it was.
- `ScreenSpace.UnitsPerPoint` is public: how big a point of the screen is at a place in the world, for a tool of one's own
  to draw at a steady size.
- `IPlacesEntity`: a component that stands or turns its entity by numbers of its own. `EditedState` holds them with the
  transform, so a gesture undone gives them back.
- `SceneCapture.Capture` takes where entities stand instead of where they are now, to write a scene without moving it.

### Fixed

- Several entities moved together keep turning if something turns them: each frame of the drag set their rotation back.
