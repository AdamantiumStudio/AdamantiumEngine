### Fixed

- A camera's flight to an object ends on the object also when it moved on the way, and when ground that came in coarse
  lifted the flight's end: the camera comes down to the place it flew to as finer ground comes in.

### Changed

- A free camera put under an entity stays under it: it goes and turns with its owner, and flies, orbits and is sent
  to a place in the world from there. Looking through it no longer takes it off its owner. Only a camera set free
  from what it followed (`Camera.LeavesHost`) comes off; `Camera.SetFreeOnHost` sets one free where it hangs. A scene file holds the turn of such a camera in
  its owner's space, so it looks the same way from its owner when the scene is opened again.
