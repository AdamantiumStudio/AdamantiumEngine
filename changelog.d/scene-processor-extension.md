### Added

- `ForwardPlusRenderingProcessor.DrawIntoScene`: what a processor derived from it draws of the scene its own way,
  after the opaque meshes and before the see-through ones, in every drawing of the scene; the draw calls it gives are
  counted with the scene's.
- `GameUniverse.CreateSceneProcessor`: the processor that draws a game's output, a `ForwardPlusRenderingProcessor`; a
  universe whose scenes hold more than meshes gives one derived from it.
