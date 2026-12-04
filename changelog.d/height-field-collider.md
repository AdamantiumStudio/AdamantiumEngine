### Added

- `HeightFieldCollider`: ground given as heights - a terrain's piece - as a collider. `SetShape` gives it a
  `HeightFieldCollisionShape`, centered where the collider stands and carried by its placement; a mesh its entity draws
  never refits it. The physics collides a static or kinematic body's with it (a dynamic body leaves it, as it does a
  mesh collider), stretched as its collider and entity are; picking meets its cells, and its outline draws them.
