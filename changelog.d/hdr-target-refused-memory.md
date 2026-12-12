### Fixed

- `HdrRenderTarget` the GPU has no memory for is said as `OutOfDeviceMemoryException`: a refused image no longer ends
  in a `NullReferenceException` that hid it, and a refused glow copy lets go of the target and the copies made before it.
