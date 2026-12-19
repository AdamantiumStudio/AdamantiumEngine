### Changed

- `IGraphicsDevice`'s drawing state is in types of the engine's own, not Vulkan's, a step to a device other than Vulkan
  behind it: `CompareFunction`, `CullMode`, `FillMode`, `StencilOperation`, `LogicOperation`, `WindingOrder`,
  `ColorWriteMask`, `TessellationOrigin` and a `BlendEquation` (its `BlendingFactor`s and `BlendingOperation`s);
  viewports and scissors are `Viewport<float>` and `Rectangle<int>`; `BufferBarrier` takes `PipelineStages` and
  `MemoryAccess`; render targets and textures made take `TextureUsage`, `TextureLayout` and `TextureAspects`;
  `DeviceWaitIdle` and `WaitForFramesInFlight` give a `GraphicsResult`; `PrimitiveTopology` is a `PrimitiveType`.
  Each enumeration has Vulkan's values, so a cast turns one into the other. `ColorBlendEquations` holds
  `BlendEquation`s; `GraphicsPresenter.Viewport` and `UniverseOutput`'s `Viewport` and `Scissor` are the new types.
  What still hands over Vulkan's own objects - command buffers, semaphores, image barriers, shaders, the surface - is
  as it was.
- `GraphicsDevice` turns them into Vulkan's only as it records the commands, into objects it reuses: a scissor set no
  longer makes three objects.
