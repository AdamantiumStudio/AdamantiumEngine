### Added

- `Adamantium.Graphics.Vulkan`, the Vulkan back end in an assembly of its own: `VulkanGraphicsDevice`, its memory,
  descriptors, samplers and pass shaders, `VulkanTextureImplementation` and `VulkanBufferImplementation`, shared surfaces
  and host frames, `GraphicsDeviceFactory` and the shader cache. Their namespaces stay `Adamantium.Graphics` and
  `Adamantium.Graphics.Effects`; `Adamantium.Multiverse` references it.
- `ITextureImplementation.CopyLayersTo`, which copies a texture array's first layers of every level into another of
  the same format and size.

### Changed

- `GraphicsDeviceFactory`, `SharedSurface`, `SharedSurfaceProducer`, `HostMemorySurfaceProducer` and
  `GraphicsDeviceExtension` moved from `Adamantium.Graphics` to `Adamantium.Graphics.Vulkan`: a project that uses them
  without `Adamantium.Multiverse` references the new package.
- `Adamantium.Graphics` no longer holds the Vulkan device and no longer references `Adamantium.Win32` or
  `QuantumBinding.Utils`. `Texture.CreateFrom` of an implementation is public, and `Texture.Nv12Size` protected.
