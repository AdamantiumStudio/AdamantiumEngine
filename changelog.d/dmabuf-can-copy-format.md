### Added

- `SharedSurface.CanCopyFrom(device, format, modifier, planeCount, width, height)`: whether the device imports a
  DMA-BUF texture of that format, DRM format modifier, planes and size - for a producer that chooses the layout of its
  frames before the first. `CanCopyFrom(device, SharedHandleType.DmaBuf, format)` says only that the device imports
  DMA-BUFs at all; a modifier it does not take was refused at every copy.
