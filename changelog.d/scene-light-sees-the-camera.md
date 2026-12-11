### Changed

- `ISceneLightDrawing.PrepareSceneLight` is handed the camera the scene is about to be seen through, so a drawing can
  work out on the card, ahead of the frame's rendering, what that camera sees.
- `IGraphicsDevice.CopyIntoTexture` fills a texture of three dimensions as well, slice after slice, with the smaller
  levels it has, and what it filled can be read by a compute shader in the same frame.
