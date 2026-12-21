### Added

- `GraphicsAdapter.VideoMemorySize`: the bytes of the adapter's largest device-local memory heap.
- `MainGraphicsDevice.SupportsHeadlessPresenter`: whether a presenter can draw without a window.
- `IGraphicsDevice.HoldSurface` and `IGraphicsDevice.SurfaceComposesWithAlpha`: hold a window's surface and ask whether
  it can be composed with its alpha, without the Vulkan surface.
- `IGraphicsDevice.WaitForTimeline` and `IGraphicsDevice.SignalTimeline`, and `TimelineSemaphore.Value`: the next
  submit waits for or signals a `TimelineSemaphore` at a value, before a neutral `PipelineStages` stage.

### Changed

- The environment map and environment captures wait for and signal their timelines through the new operations, with no
  Vulkan semaphore or stage.
- The `DrawIndirect` documentation describes the indirect commands without naming the Vulkan structure.

### Removed

- `IGraphicsDevice.GetOrCreateSurface`, which handed out the Vulkan surface: hold one with `HoldSurface`. The swapchain
  presenter takes and lets go of its surface through `VulkanInstance`. `SurfaceComposesWithAlpha` asks under the
  surfaces' lock and throws for a window whose surface nothing holds.
