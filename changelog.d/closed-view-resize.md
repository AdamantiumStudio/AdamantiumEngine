### Fixed

- A scene's view closed in the frame it was given a new size no longer takes the program down: its size was brought up to
  date on a device already gone.
- On Metal, what a frame wrote is read by the next pass through any view of its memory: a scene's depth was now and then
  read as the frame before left it, and water vanished for a frame while the camera moved.

### Added

- `IMadeGround`: a component whose ground is made while the program runs says whether it is there yet
  (`IsGroundReady`), and a game's physics waits for it. `IGravitySource` is one; ground that pulls nothing can be too.
