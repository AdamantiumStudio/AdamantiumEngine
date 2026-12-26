### Added

- Sound in the game: `AudioSource` and `AudioListener` components (inspector group `Audio`) and `AudioService`
  (`IAudioService`), registered by `GameUniverse`. While a game plays, the service mixes the scene's audio sources in
  an `AudioEngine` of its own, played to the system's default device (unheard, said in the log, where none opens).
  - `AudioSource`: a sound asset (`SoundPath`), `Volume`, `Pitch`, `Loops`, `PlaysOnStart` (as soon as it is in the
    game - at the start, or when its entity comes in or is enabled; it stops when its entity leaves or is disabled),
    `IsSpatial` with `NearDistance` and `FarDistance`, and `PlaysWhilePaused`. A spatial source is heard from where its
    entity is, moving with it (its Doppler shift by how far it went in the frame). One that plays begins again when its
    sound or how it plays changes; volume and pitch are followed as it plays. A sound that cannot be read is said in the
    log, once, and the source is silent.
  - `AudioListener`: the ears of the game. Turning one on (`IsActive`) turns the others in the scene off; of several on
    all the same the first found hears, and with none on the game is heard from the active camera, else from the
    world's origin.
  - `AudioProcessor`, the service's `MainProcessor`: plays the scene's sources and follows them. A game may put one
    derived from it in its place while no game plays, doing more in `OnStarted`, `OnFrame` and `OnStopped`, with the
    game's `Engine`, `Scene`, buses and listener position at hand.
  - `IAudioService`: `Play`, `Stop` and `IsPlaying` of an entity's source, the game's `Volume` (carried from one game to
    the next) and the `Engine` while a game plays. A paused game pauses its sound, but for the sources that play while
    it is paused - those that come in during the pause too.
- `IGameService.UpdatesWhilePaused` (`GameService` too): a service that stays awake while the game is paused, its frames
  going on, told of the pause all the same.
