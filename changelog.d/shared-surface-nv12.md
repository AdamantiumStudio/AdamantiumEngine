### Added

- Shared surfaces of NV12: `SharedSurface.CreateInDevice` and `SharedSurface.CreateExportable` take a `YCbCrConversion`
  in place of a format, and the surface is sampled as RGB through it. `SharedSurfaceDescriptor.YCbCrMatrix` and
  `YCbCrRange` carry the conversion to the consumer, and `SharedSurfaceDescriptor.YCbCrConversion` gives it whole.
- `WriteRegions` writes NV12 regions given as Y' rows then CbCr rows, with even edges. `CopyFrom` copies NV12 textures of
  other APIs (D3D11, DMA-BUF) plane by plane, widening regions to even edges. `LatchCopy` copies an NV12 frame plane by
  plane.

### Changed

- A planar format without a conversion is refused by the surface factories that take a format. A planar texture is
  refused by `UpdateTextureRegions`, and a planar format by `HostMemorySurfaceProducer` and host-memory imports.
