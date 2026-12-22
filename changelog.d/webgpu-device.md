### Added

- `Adamantium.Graphics.WebGpu`, a back end for applications in the browser, on the bindings of `Adamantium.WebGpu`:
  devices, buffers, textures, effects of vertex and pixel shaders, rendering into textures, copies between them, and
  frames shown on a canvas of the page, named by the number in its `data-adamantium-canvas`. It does not run compute
  shaders yet. Buffers made for `StorageBuffer` lie in one buffer of the card, and their device address is the offset
  there, as the effects compiled to WGSL read them.
- `GraphicsDeviceFactoryBuilder.WithWebGpuBackend()`. `WithPlatformBackends()` takes WebGPU in a browser and Vulkan
  everywhere else. A browser gives its graphics card later: `IGraphicsDeviceFactory.OpenAsync()` ends once it has, and
  `BuildAsync()` gives a factory opened already.
- `Adamantium.FX` is built for `net11.0-browser` too, where the text's effect is in WGSL; the others stay with Vulkan.
  Its `Includes/TargetModel.fxh`, taken from the UI, is what an effect writes once for both: pointers and colors in four
  bytes.
- `AdamantiumShaderTargets` may be `Wgsl` alone, and may be given to one effect as metadata of its `AdditionalFiles`. A
  back end asked to draw with an effect that has no shaders for it says so.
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
- Glyphs that could not be rasterized in the background were left out without a word; the error is logged.
