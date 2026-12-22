### Added

- `Adamantium.Graphics.WebGpu`, a back end for applications in the browser, on the bindings of `Adamantium.WebGpu`. So
  far it makes a device, its buffers and textures; it does not draw yet. Buffers made for `StorageBuffer` lie in one
  buffer of the card, and their device address is the offset there, as the effects compiled to WGSL read them.
- `GraphicsDeviceFactoryBuilder.WithWebGpuBackend()`, and `BuildAsync()` for the back ends whose device comes later, as a
  browser's does. `WithPlatformBackends()` takes WebGPU in a browser and Vulkan everywhere else.
- `ITexture.ToImageAsync` and `IBuffer.GetDataAsync`, which read back without holding the thread: the only way in a
  browser, and the same as `ToImage` and `GetData` on Vulkan.
- `MainGraphicsDevice` and `RenderDevice`, what the devices of every back end do alike: the list of render devices,
  retired resources, the loss of the device, the drawing state and the registered resources.
- `TextureRegionUpdate.CheckFits`, which refuses a region a texture has no place for.
