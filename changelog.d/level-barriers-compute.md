### Fixed

- The device's barriers made render targets, rendered levels and copied-into textures readable by fragment shaders
  only, and waited only for fragment shaders before writing them again, so a compute shader could read before the
  writes landed or while the next ones began. `BeginRendering`, `EndRendering`, `TransitionToRenderTarget`,
  `TransitionToShaderRead`, `TransitionToBlend`, `TransitionImagesAfterRendering`, `CopyRegion` and `CopyIntoLayer`
  now take in the compute stage too, as texture uploads and mipmap filling already did.
