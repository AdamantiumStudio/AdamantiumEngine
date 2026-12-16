### Added

- `AudioEngine.SetSpatializer(ISpatializer)` hands what is heard of the voices placed in space to a class of the
  application's, in place of their pan. For every voice heard it is given a `SpatialBlock`: the voice's samples, as loud
  as they are heard, where the voice is in the listener's axes, and the two channels to fill. A voice that ends or falls
  silent is given one block of silence more. One that throws is taken off and the voices are panned again
  (`AudioEngine.ProcessorProblem`).
- `Listener.Up` and `Listener.Forward`: which way the one who hears faces, beside `Listener.Right`.
- `AudioEngine.Settings` and `AudioEngine.BlockFrames`.

### Fixed

- An `AudioListener` on an entity that is not a camera heard its left on the right: it now faces the way the entity does,
  as a third-person camera behind it looks. On a camera, or on an entity under one, it hears as that camera looks.
