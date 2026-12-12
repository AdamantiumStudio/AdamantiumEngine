### Added

- `ForwardPlusRenderingProcessor.DrawIntoScene`: what a processor derived from it draws of the scene its own way,
  after the opaque meshes and before the see-through ones, in every drawing of the scene; the draw calls it gives are
  counted with the scene's.
- `ForwardPlusRenderingProcessor.ViewLights` and `ViewEnvironment`: the lights of the view being drawn, on the card
  with each cluster's list of them (`ViewLights`), and the environment its PBR surfaces are lit by - the sky's cubes
  and the environment captures it lies among (`ViewEnvironment`) - so what a derived processor draws into the scene is
  lit as the meshes are.
- `GameUniverse.CreateSceneProcessor`: the processor that draws a game's output, a `ForwardPlusRenderingProcessor`; a
  universe whose scenes hold more than meshes gives one derived from it.
