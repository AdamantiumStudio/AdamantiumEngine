### Changed

- Compiled effects are format version 5: a texture parameter says whether it is an array of layers. Rebuild effects
  compiled before.

### Fixed

- Vulkan: a texture parameter with nothing bound reads a stand-in of the kind its shader declares - an array, a cube, a
  volume -, not a plain 2D texture for all of them, which the validation layer reported at every such draw.
