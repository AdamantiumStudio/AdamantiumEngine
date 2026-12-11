### Added

- `Buffer.SetDataAside`: fills a buffer in the card's own memory without waiting for the card - what the device draws
  from then on reads the data.
- A texture whose `DesiredImageLayout` is its `InitialLayout` is made without a layout transition, and so without waiting
  for the card: for one whose whole content is written first.

### Fixed

- A mesh drawn for the first time no longer stops the frame until the card is done with it: `MeshGeometryCache` uploads
  without waiting, so a world that streams its pieces in keeps its frame rate.
