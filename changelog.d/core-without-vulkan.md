### Added

- `VulkanSettings`: the instance and device extensions, the layers and their folders the engine asks Vulkan for.
  `WithVulkanBackend(vulkan => ...)` changes them where the back end is chosen.
- `SamplerDescription`, `TextureAddressMode` and `SamplerBorderColor`: how a sampler reads a texture, in the engine's own
  terms.
- `GraphicsAdapterType`, and on `GraphicsAdapter` `Name`, `Type`, `MaxTextureDimension2D` and `MaxTextureArrayLayers`.
- `IMainGraphicsDevice.MemoryBlockBytes`: the bytes of device memory held in shared blocks.

### Changed

- `Adamantium.Graphics.Core` and `Adamantium.Graphics` no longer reference Vulkan; only the back end,
  `Adamantium.Graphics.Vulkan`, does. The Vulkan loader and the shader object layer come with it.
- `GraphicsAdapter` is neutral: what a graphics card is, its limits and what it can do. What only Vulkan has - the
  physical device, its properties, queue families, memory types and external handles - is the back end's own.
- `GraphicsSettings` holds what every back end takes: the descriptor model, the texture array capacity, the frames in
  flight and the text edges. The extensions and layers moved to `VulkanSettings`.
- `SamplerState` is made from a `SamplerDescription` and gives it as `Description`, instead of a Vulkan `Info`.
- `PresentationParameters.ImageSharingMode` is a `TextureSharing`.
- `VulkanInstance` moved to `Adamantium.Graphics.Vulkan`; the graphics cards it found are the back end's own.

### Fixed

- A window's swapchain is set up for the queue family that shows its frames: the graphics one where it can. It was
  always taken for the first family, so a card whose graphics family is another shared its images between two families
  for nothing, and one whose first family shows no frames was set up for it all the same.

### Removed

- From `Adamantium.Graphics.Core`, now the Vulkan back end's own: `IDescriptorHeapManager`, `IDeviceMemoryAllocator`,
  `IMemoryAllocation`, `SemaphoreWait`, `SemaphoreSignal`, `VertexUtils`, `SurfaceExtensions`,
  `PhysicalDeviceExtension`, `QueueFamilyContainer` and `QueueFamilyInfo`.
- `IMainGraphicsDevice.MemoryAllocator`; `MemoryBlockBytes` gives what was asked of it.
