### Added

- Compute shaders run in a browser: `IGraphicsDevice.Dispatch` within a frame. Work of no frame (`SubmitCompute`) and
  copies of a buffer into a texture stay with Vulkan.
- Particles (`IParticleSystem`) work in a browser, their effect compiled to WGSL beside the text's.
- `Includes/TargetModel.fxh`: a compute shader compiled to WGSL writes through a `POINTER`, and `ATOMIC_ADD` counts what
  many of its threads add. For Vulkan they are the plain code, the shaders the same bytes as before.
- `DynamicBufferPool` may be made of pages without addresses.
