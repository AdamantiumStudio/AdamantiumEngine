### Added

- `IGraphicsDevice.DrawIndexedIndirect`: an indexed draw whose counts a shader wrote, on Metal, Vulkan and WebGPU; and
  `RenderGeometry.DrawIndirect`, which draws a mesh's geometry so. What a compute pass chooses to draw is drawn without
  the processor knowing how much of it there is.
