### Changed

- `IGraphicsDevice`'s drawing state is in types of the engine's own, not Vulkan's, a step to a device other than Vulkan
  behind it: `CompareFunction`, `CullMode`, `FillMode`, `StencilOperation`, `LogicOperation`, `WindingOrder`,
  `ColorWriteMask`, `TessellationOrigin` and a `BlendEquation` (its `BlendingFactor`s and `BlendingOperation`s);
  viewports and scissors are `Viewport<float>` and `Rectangle<int>`; `BufferBarrier` takes `PipelineStages` and
  `MemoryAccess`; render targets and textures made take `TextureUsage`, `TextureLayout` and `TextureAspects`;
  `DeviceWaitIdle` and `WaitForFramesInFlight` give a `GraphicsResult`. Each enumeration has Vulkan's values, so a
  cast turns one into the other. `ColorBlendEquations` holds `BlendEquation`s; `GraphicsPresenter.Viewport` and
  `UniverseOutput`'s `Viewport` and `Scissor` are the new types. What still hands over Vulkan's own objects - command
  buffers, semaphores, image barriers, shaders, the surface - is as it was.
- `PrimitiveType` is an enumeration with Vulkan's values, no longer a wrapper of Vulkan's `PrimitiveTopology` that
  turned into it and back. A mesh's topology - `MeshGeometry`, `SceneData`'s geometry, `MeshData.TopologyOverride` -
  is a `PrimitiveType` too, and so is the drawing's: `RenderState`, `RenderGeometry`, `MeshDrawKey`.
- `RenderState.CullMode`, `MeshDrawKey.CullMode` and `MeshRenderExtensions.CullModeOf` are the engine's `CullMode`.
- The Vulkan device is `VulkanGraphicsDevice`, no longer `GraphicsDevice`. It turns the engine's types into Vulkan's
  only as it records the commands, into objects it reuses: a scissor set no longer makes three objects.
- Nothing casts an `IGraphicsDevice` to `VulkanGraphicsDevice` any more: everything goes through the interface.
  `IGraphicsDevice` gains `DescriptorManager`, `RegisteredResourceCount`, a `Draw` of a vertex buffer and
  `CreateEffectPassShaderCache`, which leaves `IGraphicsDeviceFactory`. `Texture.Load` and `TextureCube.Load` take an
  `IGraphicsDevice`. The device hands itself to the effect passes it makes.
- `IDeviceMemoryAllocator.Allocate` gives an `IMemoryAllocation`, and disposing it gives the memory back; the allocator
  tells its `BytesInBlocks`. `DeviceMemoryAllocator.Free` and `VulkanGraphicsDevice.MemoryAllocator` are gone. The
  allocation's memory is still Vulkan's `DeviceMemory`, and the memory types it is asked for are Vulkan's.
- Drawing a vertex buffer before any effect pass is applied throws, as the other draws do.
- How long a frame waited on its fence is `IGraphicsDevice.LastFenceWaitMs`, each device's own and always measured; the
  static `LastFenceWaitMs` and `MeasureFenceWait` of the Vulkan device are gone.
- `TextureDescription` holds no Vulkan enumeration: its `Format` is a `SurfaceFormat` (whose `Value` is still Vulkan's
  format), `Usage` a `TextureUsage`, both layouts
  `TextureLayout`s, `ImageAspect` `TextureAspects`, and the new `TextureSharing` and `TextureTiling` take the place of
  Vulkan's sharing mode and tiling. `ImageType` and `Flags` are gone: what kind of image it is, and whether it is a
  cube, comes from `Dimension`. Turning a description into an `ImageCreateInfo` is the Vulkan device's own business.
  `TextureUsage` gains `HostTransfer`, `TextureAspects` the three planes.
- The textures' public making takes the engine's types too: the `Texture` constructors, `Texture.New`, `CreateFrom`,
  `CreateArrayFrom` and `Load`, `TextureCube.New` and `Load`, `RenderTarget.New` and `DepthStencilBuffer.New`. The
  `CreateFrom` of an image the caller made still takes Vulkan's image.
- `ITexture.ImageLayout` is `ITexture.Layout`, a `TextureLayout`, and `ITexture.ImageAspect` is `TextureAspects`;
  `TransitionImageLayout` and `RecordLayoutTransition` take a `TextureLayout`.
