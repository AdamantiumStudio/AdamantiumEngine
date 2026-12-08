### Added

- `IGameProcessor`: a processor of a `GameService` that works while a game plays. Attached to the service like any
  processor (`AttachProcessor`), it is told as the service is - `Start(scene)` after the service began its state,
  `Pause`, `Resume`, `ComponentEdited`, and `Stop` before the service lets its state go, last started first - and run
  in the service's frames between. One that fails to start ends its service's start - those started before it are
  stopped, the service's state let go - and the service sleeps for the game. A pause or a going on reaches every
  processor though one throws.
- `GameService.OnStarted`: called once a game's processors started - where a service sets going what runs on what they
  made, as the physics starts its simulation's thread.
- `AudioService.GameBus` and `PausedBus`: the buses of the game playing, for a game's own audio processor.

### Changed

- Sound in the game goes through the common processor mechanism: `AudioProcessor` is an
  `EntityProcessor<AudioService>` and an `IGameProcessor`, attached by whoever builds the universe - `GameUniverse`
  attaches one. `AudioService.MainProcessor` is gone. With no audio processor attached the game is silent and
  `IAudioService.Play` says so. A processor detached while a game plays stops the voices it played.
- The physics likewise: `PhysicsProcessor` is an `EntityProcessor<PhysicsService>` and an `IGameProcessor`, attached
  by `GameUniverse`; the service runs it around its steps. `PhysicsService.MainProcessor` is gone. With no physics
  processor nothing moves, and asking the physics of an entity throws as for one it does not move. A processor detached
  while a game plays takes its bodies out of the simulation.
- A second physics or audio processor attached beside the first - which would lay every body out, or play every
  source, twice - refuses to start, saying to detach the first to put it in its place.
