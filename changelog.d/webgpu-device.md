### Added

- `Adamantium.Graphics.WebGpu`, a back end for applications in the browser, on the bindings of `Adamantium.WebGpu`:
  devices, buffers, textures, effects of vertex and pixel shaders, rendering into textures, copies between them. It does
  not show frames on a canvas yet, nor run compute shaders. Buffers made for `StorageBuffer` lie in one buffer of the
  card, and their device address is the offset there, as the effects compiled to WGSL read them.
- `GraphicsDeviceFactoryBuilder.WithWebGpuBackend()`, and `BuildAsync()` for the back ends whose device comes later, as a
  browser's does. `WithPlatformBackends()` takes WebGPU in a browser and Vulkan everywhere else.
- `ITexture.ToImageAsync` and `IBuffer.GetDataAsync`, which read back without holding the thread: the only way in a
  browser, and the same as `ToImage` and `GetData` on Vulkan.
- `MainGraphicsDevice` and `RenderDevice`, what the devices of every back end do alike: the list of render devices,
  retired resources, the loss of the device, the drawing state and the registered resources. `EffectPassBase`,
  `EffectResourceLinker`, `DynamicBufferPool` and `VertexStructure` are the same for effect passes and vertices.
- `TextureRegionUpdate.CheckFits`, which refuses a region a texture has no place for, and `RenderingDescription.Check`,
  which refuses targets that cannot be drawn into together.

### Changed

- The position a vertex shader gives in WGSL has Y up, as WebGPU's clip space has; effects are written with Y down, as
  for Vulkan.

### Fixed

- A Vulkan device refused for an extension the machine lacks could end the whole process later, as what was half made
  was collected.
- `AdamantiumShaderTargets` given as `Spirv;Wgsl` reached the effects generator as `Spirv` alone.
