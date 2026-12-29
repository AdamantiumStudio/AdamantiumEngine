### Added

- `StepActions.FrameOf` tells a step hook the frame of reference a body is in, and `IPhysicsService.TryFindFrame` the
  frame of a gravity source: a hook that holds things of its own in the world - soft soil a wheel rolls in - can tell
  those of a planet from those of the world.
- `StepActions.StepNumber` tells a step hook which step of the simulation it is in, the same for all of them.
