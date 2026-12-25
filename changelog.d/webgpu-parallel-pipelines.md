### Added

- `IGraphicsDevice.IsFrameIncomplete`: draws were left out of the frame, as their shaders are still being made. Draw the
  next frame until it is whole. Only the WebGPU back end leaves draws out.

### Changed

- In a browser the shaders of what is drawn on a canvas are made side by side in the background, where the page waited for
  one after another. A frame that lacks some is held back for a tenth of a second at most, then shown without what they
  draw. What is drawn into textures, or with the stencil, waits for its shaders as before.
