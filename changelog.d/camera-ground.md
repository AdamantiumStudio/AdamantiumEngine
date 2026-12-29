### Fixed

- A camera orbiting its subject in a game no longer goes into the ground - a vehicle turned over, or the camera turned
  down past it: the game's physics tells each orbiting camera the ground straight under it (`Camera.TellGround`), its
  subject's own body passed by, and a module can tell it a ground of its own the same way. Placed round its subject,
  the camera is lifted straight up to `Camera.GroundClearance` over the highest ground told, still looking at its
  subject. `Camera.Ground` holds it up as before; the higher of the two does. A paused game keeps its physics awake
  for this alone (`PhysicsService.UpdatesWhilePaused`), so a camera turned while paused keeps out of the ground too.
