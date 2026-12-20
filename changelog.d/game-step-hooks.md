### Added

- A game's code works on the simulation itself through `IPhysicsService`: `TryFindBody` gives the body the physics made
  of an entity, `AddStepHook` and `RemoveStepHook` have an `IStepHook` told of each step of the game playing - what
  pushes the bodies by rules of its own, a vehicle's wheels say - without a physics processor of its own in the stock
  one's place. A hook goes with the game's simulation when the game stops.
