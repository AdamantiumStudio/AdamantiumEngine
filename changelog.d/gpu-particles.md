### Added

- Particles simulated on the card: `IParticleSystem` (`Adamantium.Graphics.Particles`) emits, moves and kills them in
  compute passes and draws the living as quads facing the camera, their count taken from the card (`DrawIndirect`).
  What they do and look like is read from an `IParticleSettings`: rate, shape, speed, life, spin, gravity, drag, a
  curl-noise swirl, size, color and opacity along their life, added or laid over what is behind. `Burst` emits a
  number at once on top of the rate; `IsQuiet` tells when none can be living any more. `IsFlat` keeps them in the
  emitter's plane, as a 2D effect wants; `Settings` is replaced whole by one who copies them as they change.
  `Look` draws each one a disc or a flame's tongue: round at its base, narrowing to a tip the way it moves, its sides
  licked by noise as it lives - drawn by the shader, with no texture.
- `ParticleLook.Paper`, a scrap tumbling as confetti does, and `ParticleLook.Streak`, a thin streak drawn out the way it
  moves, as a hot spark or a drop is.
- `IParticleSettings.SizeSpread`: each particle's own size falls either way of the sizes by that part, as near and far
  snowflakes do.
- `ParticleEmitter`, a component whose fields are those settings, a fire of flame tongues as it is made: the Forward+
  pass steps the scene's emitters before the frame and draws their particles after its surfaces, before the glow, in 2D
  and 3D alike.

### Removed

- `ParticleEngine`, the empty stub `IParticleSystem` takes the place of.
