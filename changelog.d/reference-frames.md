### Added

- Frames of reference in `PhysicsSimulation`: `AddFrame`, `MoveFrame`, `RemoveFrame` and `SetGravity`. The bodies put in
  a `ReferenceFrame` go and turn with it, are simulated as if it stood still and meet only each other, so what rests on
  ground that flies and spins rests there. What is asked and read of them stays in the world's axes.
- `GravityField`: a pull alike everywhere, or toward the frame's origin as a round body's.
- `IGravitySource`: a component whose entity pulls others toward its center. In a game the physics makes it a frame of
  reference: bodies cross over to the one that pulls them most, what joints hold to them with them, and nothing steps
  while the ground under a body is still being made.
- `TriangleMeshCollisionShape` can be a piece of a larger surface (`GoesOnPastRim`): a body moving from one piece to the
  next catches on nothing.
- `MeshCollider.SetShape` takes triangles made ready, off the world's thread, in place of its entity's mesh.

### Changed

- **Breaking:** a step hook asks the gravity of a body, `StepActions.GravityOf`, in place of `StepActions.Gravity`: it
  is not the same everywhere any more.
