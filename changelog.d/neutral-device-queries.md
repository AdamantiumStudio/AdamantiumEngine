### Added

- `IGraphicsDevice.SupportsHeadlessPresenter`: whether a presenter can draw without a window.
- `IGraphicsDevice.VideoMemorySize`: the bytes of the adapter's largest device-local memory heap.
- `IGraphicsDevice.SurfaceComposesWithAlpha`: whether the surface of a window can be composed with its alpha.
- `IGraphicsDevice.WaitForTimeline` and `IGraphicsDevice.SignalTimeline`, and `TimelineSemaphore.Value`: the next
  submit waits for or signals a `TimelineSemaphore` at a value, before a neutral `PipelineStages` stage.
- `IGraphicsDevice.CreateSwapChainPresenter`: the device's own swapchain on a window, or without one for
  `PresenterType.Headless`; `GraphicsPresenter.Create` asks it for both.

### Changed

- The environment map and environment captures wait for and signal their timelines through the new operations, with no
  Vulkan semaphore or stage.
- The `DrawIndirect` documentation describes the indirect commands without naming the Vulkan structure.
- `SwapChainGraphicsPresenter` is abstract and neutral: it keeps the frame render targets, `ComposesWithAlpha`,
  `NeedsRebuild` and the resize with its rebuild; each back end derives its own swapchain from it. The Vulkan one,
  with the surface, present modes, semaphores and present fences, is internal to `Adamantium.Graphics.Vulkan`.
- `HeadlessPresenter` derives from the Vulkan swapchain presenter and is internal to `Adamantium.Graphics.Vulkan`;
  `IGraphicsDevice.CreateSwapChainPresenter` makes it for `PresenterType.Headless`.
- `GraphicsPresenter.AcquireNextImage` takes no fence or semaphore.
- `GraphicsPresenter.SurfaceExtent` is `SurfaceSize`, a `Size<uint>`.

### Removed

- `IGraphicsDevice.GetOrCreateSurface`, `IGraphicsDevice.ReleaseSurface` and `IDestroyableDevice.Destroy(SwapchainKHR)`:
  the swapchain presenter holds its surface and swapchain itself.
- `IGraphicsDevice.GetRenderFinishedSemaphore`, which read semaphores that were never made.
- `GraphicsPresenter.ConvertState`, which turned a Vulkan result into a presenter state.
