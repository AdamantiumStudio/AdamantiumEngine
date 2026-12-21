### Added

- `IGraphicsDevice.SupportsHeadlessPresenter`: whether a presenter can draw without a window.
- `IGraphicsDevice.VideoMemorySize`: the bytes of the adapter's largest device-local memory heap.
- `IGraphicsDevice.SurfaceComposesWithAlpha`: whether the surface of a window can be composed with its alpha.
- `IGraphicsDevice.WaitForTimeline` and `IGraphicsDevice.SignalTimeline`, and `TimelineSemaphore.Value`: the next
  submit waits for or signals a `TimelineSemaphore` at a value, before a neutral `PipelineStages` stage.

### Changed

- The environment map and environment captures wait for and signal their timelines through the new operations, with no
  Vulkan semaphore or stage.
- The `DrawIndirect` documentation describes the indirect commands without naming the Vulkan structure.
