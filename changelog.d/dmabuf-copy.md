### Added

- `SharedSurface.CopyFrom` takes a texture of another API on Linux, shared as a DMA-BUF: its planes (`DmaBufPlane` -
  descriptor, offset, row pitch) and the DRM format modifier they are laid out by, copied on the GPU and done when the
  call returns, as a D3D11 texture is on Windows; planes given as descriptors of their own are told by the buffer
  behind them (`PosixInterop.InodeOf`). `SharedHandleType.DmaBuf`; `CanCopyFrom` tells whether the device imports one
  (`VK_EXT_external_memory_dma_buf`, `VK_EXT_image_drm_format_modifier` and `VK_EXT_queue_family_foreign`, now enabled
  where the device has them), `GraphicsAdapter.ImportsDmaBuf` whether it takes a given modifier in so many planes and
  at that size. `GraphicsAdapter.RenderNode`: the adapter's DRM render node, as other processes on Linux pick a GPU by.
  The copy waits for the writes still pending on the buffer - the producer's drawing of the frame - taken from the
  kernel as a sync file (Linux 6.0) and imported as a semaphore, not left to the driver's implicit sync, which not every
  driver has. A buffer the producer draws into again is the image imported before - the surface keeps the last few,
  given back to the producer after each copy - so a frame is not an import of its own. `IGraphicsDevice.SubmitAside`
  takes a list of semaphores to wait for;
  `GraphicsAdapter.GetBinarySemaphoreFeatures`.

### Changed

- `HostMemorySurfaceProducer` works on any device: where the device does not import the memory shared through a file -
  RADV refuses it though it says it can - each frame is copied into a buffer of the device's own and from there into
  the slot. `HostMemorySurfaceProducer.CanProduce` is gone, as is the universe output's error for a device without it.

### Fixed

- A texture laid out by a DRM format modifier no longer asks the device of its format through the query that has no
  room for the modifier: RADV crashed the process on it.
- Memory imported from another process is of a type its handle allows: a texture asked for in device memory whose
  handle allows only system memory was refused.
- A texture handed to its device to be freed (`AddToDeferDisposeQueue`), or disposed, binds the stand-in in a draw
  recorded after that, in both descriptor models: a frame drawn again from a scene built before the hand-over - a
  window resized while its content is not built anew yet - wrote the texture's descriptor once it was freed and
  crashed the process in the driver. `GraphicsResource.IsRetired` tells it.
