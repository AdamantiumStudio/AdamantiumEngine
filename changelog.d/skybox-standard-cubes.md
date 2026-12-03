### Changed

- A skybox's cube is read as cube files are laid out by the tools that make them: +Y up, +X right, +Z ahead. It was
  read in the engine's own directions, whose up is -Y, so a cube made by such a tool was drawn upside down, and the
  environment light it gave came from the wrong side. `SceneBackgroundProcessor` turns the world's directions into the
  file's once, for the background and for the PBR surfaces alike.
