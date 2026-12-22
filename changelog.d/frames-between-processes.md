### Added

- Frames go between processes on Metal: `HostMemorySurfaceProducer` and `SharedSurface.Import` of a
  `SharedHandleType.HostMemory` surface work there as on Vulkan, and either side may draw through either of the two.
- `Buffer.ImportHostMemory` makes a buffer of the process's own memory, with no copy, on a device that takes it
  (`ISurfaceSharing.HostMemoryAlignment` is not 0): Metal, and Vulkan with `VK_EXT_external_memory_host`.
- `IGraphicsDevice.CopyIntoBuffer` copies a picture just drawn into a buffer, for the processor to read.
- `GraphicsAdapter.DeviceUuid` on Metal, the same as Vulkan gives the card.

### Changed

- `HostMemorySurfaceProducer` is made without a device and is the same for every back end: it copies on the device that
  makes the frame.
- A buffer for reading back is made on a Vulkan card with no cached host memory too, in memory that is not cached.
- `IGraphicsDevice.SubmitCompute` throws `OutOfDeviceMemoryException` when the Vulkan card has no memory to submit it.

### Fixed

- On Metal the signals of a frame broken off before its `Submit` go with the next one submitted, as on Vulkan: whoever
  waited for their value waited for good.
