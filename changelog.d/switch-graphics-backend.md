### Added

- The graphics back end can be changed while the application runs: `IGraphicsDeviceService.GraphicsDeviceFactory` can be
  set, and the devices are made again through the new factory, as after a lost device.
- `RenderingProcessor.ReleaseDeviceResources`: a processor lets go of what `CreateDeviceResources` made while the old
  device is still alive. Before, it did so on the new one, after the old was gone, which Metal does not allow.

### Changed

- The Metal back end says it runs only where the graphics card has Metal 4: after `WithMetalBackend()` a Mac without it
  goes on to the next back end given, where making the device failed before.

### Removed

- `RenderingProcessor.SpriteBatch`, `OnDeviceChangeBegin` and `OnDeviceChangeEnd`: nothing called or used them.
