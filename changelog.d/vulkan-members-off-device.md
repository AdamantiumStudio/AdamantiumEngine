### Added

- `IMainGraphicsDevice`: the neutral face of the device of one graphics card - its settings, adapter, features,
  resource-loader device, descriptor manager, shader caches, memory allocator and render devices, the retired
  resources, `WaitIdle`, `ReportLost` and `RefuseMemory`. `IGraphicsDeviceFactory.CreateMainDevice` makes one.
- `ITimelineImplementation` and `IGraphicsDevice.CreateTimelineImplementation`: a `TimelineSemaphore` holds what its
  back end made for it, as a texture or a buffer does.

### Changed

- The main device is the Vulkan back end's own `VulkanMainGraphicsDevice`, internal to `Adamantium.Graphics.Vulkan`.
  `IGraphicsDevice.MainDevice` and `IGraphicsDeviceService.MainGraphicsDevice` are `IMainGraphicsDevice`;
  `DeviceWaitIdle` on it is `WaitIdle`.
- The Vulkan classes take the Vulkan device they belong to when they are made, and hold it typed: no cast to it is
  left. A device handed to a shared surface or a surface producer is looked up among the card's own devices, and one
  of another card is refused with an `ArgumentException`.
- `TimelineSemaphore` names no Vulkan type: its semaphore is the Vulkan implementation's.
- `HostSlotBuffer`, `HostFrameRings` and `ImportedFrameRing` moved to the Vulkan back end, as
  `ImportedHostMemoryBuffer`, `ImportedFrameRings` and `ImportedFrameRing`.
- `GraphicsPresenter.GraphicsDevice` is abstract: each presenter gives its own device, typed in its back end. A
  presenter makes its render target and depth buffer in its own constructor, once it holds its device.
- `DeviceMemoryAllocator`, `DescriptorSetManager` and `DescriptorHeapManager` are internal to the Vulkan back end.
- `GraphicsResource.MarkRetired` is public, for the back ends' main devices.
- The consumer's side of `SharedSurface` says what it does: `LatchCopy` is `CopyNewestFrame`, `LatchedCopy` is
  `FrameCopy`, `LatchNewFrame` is `TakeNewFrame`. On `ISharedSurfaceImplementation`, `CopyLatched` is
  `CopyFrameAndRelease` and `LatchHostFrame` is `CopyNewestHostFrame`.
- A remote universe output lets its frame producer go with the graphics device, as it does its presenter: the next
  frame makes one on the device that comes.

### Fixed

- `IMainGraphicsDevice.GraphicsDevices` is the devices of the moment it is read, not a list that changes while another
  thread makes or lets go of a device; `GetDeviceById` reads them under the same lock.
- `IMainGraphicsDevice.RemoveDevice(null)` does nothing instead of throwing.

### Removed

- From `IGraphicsDevice`, the Vulkan members neutral code no longer uses: `CurrentCommandBuffer`, both `SubmitAside`,
  `AddWaitSemaphore`, `AddSignalSemaphore`, `CreateTimelineSemaphore`, `TimelineValueOf`, `MapMemory`, `UnmapMemory`,
  `BeginSingleTimeCommand`, `AbandonSingleTimeCommand`, `EndSingleTimeCommand`, `LogicalDevice`, `GetCurrentFence`,
  `CreateTextureFromImage`, both `InsertImageMemoryBarrier`, `SetObjectDebugName`, `GraphicsQueue` and
  `GraphicsQueueLock`. They stay on the Vulkan device.
- `IDestroyableDevice`, whose `Destroy` overloads took Vulkan objects.
- `IDescriptorManager.BindTo`, now the Vulkan descriptor managers' own.
- `IGraphicsDeviceFactory.Create`, `CreateDescriptorManager`, `CreateMemoryAllocator` and
  `CreateEffectPassShaderCache`: the main device makes them itself.
