### Added

- `SceneRenderingProcessorAttribute`: a library names on its assembly a `RenderingProcessor` it brings to the scenes of
  a game that uses it. `GameUniverse.AttachSceneRenderingProcessors` attaches one of each processor the game's code - or
  code it refers to, through any depth - names to the rendering of its output
  (`SceneRenderingProcessorAttribute.FindProcessors` finds them); the host calls it once the game's code is given,
  before the scene is built. A game that references a library of scene controls has them drawn, with nothing of its own
  to write.
- `Entity.NoteChanged` is public: a component with values of its own kind - not a `Component` - tells its entity it
  changed.

### Changed

- `GameUniverse` no longer draws the scene's controls by itself: their library brings its processor by the attribute.
