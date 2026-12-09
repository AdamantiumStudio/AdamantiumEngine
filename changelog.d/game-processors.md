### Added

- `IGameProcessor`: a processor of a `GameService` that works while a game plays. Attached to the service like any
  processor (`AttachProcessor`), it is told as the service is - `Start(scene)` after the service began its state,
  `Pause`, `Resume`, `ComponentEdited`, and `Stop` before the service lets its state go, last started first - and run
  in the service's frames between. One attached while a game plays starts at once, paused if the game is; one detached
  while a game plays is stopped. One that fails to start ends its service's start - those started before it are
  stopped, the service's state let go - and the service sleeps for the game; one failing to start as it is attached
  during a game is not attached. A pause or a going on reaches every processor though one throws.
- `IEntityProcessor.AllowsMultiple`: whether a service may have more than one processor of its kind - the class that
  says it may not, and those derived from it. `AttachProcessor` refuses one that does not while one of its kind is
  attached.
- `EntityService.OnProcessorAttached` and `OnProcessorDetached`: where a service sets a processor going with what it
  does now, and ends its part.
- `GameService.State` (`GameServiceState`: stopped, starting, playing, paused, stopping): where the service is in its
  game - what a processor stopped asks to know whether the game goes on without it, or ends.
- `GameService.OnStarted`: called once a game's processors started - where a service sets going what runs on what they
  made, as the physics starts its simulation's thread.
- `AudioService.GameBus` and `PausedBus`: the buses of the game playing, for a game's own audio processor.

### Changed

- Sound in the game goes through the common processor mechanism: `AudioProcessor` is an
  `EntityProcessor<AudioService>` and an `IGameProcessor`, attached by whoever builds the universe - `GameUniverse`
  attaches one. `AudioService.MainProcessor` is gone. With no audio processor attached the game is silent and
  `IAudioService.Play` says so. A processor detached during a game stops the voices it played.
- The physics likewise: `PhysicsProcessor` is an `EntityProcessor<PhysicsService>` and an `IGameProcessor`, attached
  by `GameUniverse`; the service runs it around its steps. `PhysicsService.MainProcessor` is gone. With no physics
  processor nothing moves, and asking the physics of an entity throws as for one it does not move. A processor detached
  during a game takes its bodies out of the simulation.
- `AudioProcessor` and `PhysicsProcessor` do not allow multiple: a second one - derived from the engine's, too - which
  would play every source, or lay every body out, twice, is refused as it is attached.
