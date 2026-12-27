### Changed

- `TransformService` updates the cameras of the scenes shown, right before it places what is in them; `InputService` only
  steers. A universe whose cameras were updated by `InputService` alone needs a `TransformService`; make it after the
  `InputService`, so that input shows in the same frame. One that called `Camera.Update` by hand each frame should stop:
  a second update forgets the surface the camera was told of (`Camera.TellSurface`).

### Fixed

- The cameras of a universe without an `InputService` were never updated: one turned went on looking where it had, and a
  scene could stay black.
