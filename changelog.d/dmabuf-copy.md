### Added

- `SharedSurface.CopyFrom` takes a texture of another API on Linux, shared as a DMA-BUF: its planes (`DmaBufPlane` -
  descriptor, offset, row pitch) and the DRM format modifier they are laid out by, copied on the GPU and done when the
  call returns, as a D3D11 texture is on Windows; planes given as descriptors of their own are told by the buffer
  behind them (`PosixInterop.InodeOf`). `SharedHandleType.DmaBuf`; `CanCopyFrom` tells whether the device imports one
  (`VK_EXT_external_memory_dma_buf`, `VK_EXT_image_drm_format_modifier` and `VK_EXT_queue_family_foreign`, now enabled
  where the device has them), `GraphicsAdapter.ImportsDmaBuf` whether it takes a given modifier in so many planes and
  at that size. `GraphicsAdapter.RenderNode`: the adapter's DRM render node, as other processes on Linux pick a GPU by.

### Fixed

- A texture laid out by a DRM format modifier no longer asks the device of its format through the query that has no
  room for the modifier: RADV crashed the process on it.
- Memory imported from another process is of a type its handle allows: a texture asked for in device memory whose
  handle allows only system memory was refused.
