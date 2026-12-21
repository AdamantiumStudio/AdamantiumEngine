### Added

- A builder of the device factory from the back ends the application draws with, the preferred first:
  `GraphicsDeviceFactory.Create().WithVulkan().Build()` takes the first back end that runs on this platform
  (`IGraphicsBackend`, `GraphicsDeviceFactoryBuilder`, in Adamantium.Graphics.Core). Vulkan gives `WithVulkan()`;
  Adamantium.Multiverse gives `WithPlatformBackends()`, the platform's back ends when the application names none, which
  `UniverseBuilder` and `GraphicsDeviceService(isInDebug, settings)` use.
- `IGraphicsDevice.EnsureShadersCompiled()` and `IGraphicsDevice.ShaderCompileResultsVersion`: the application's
  shaders compiled before anything is shown, and the version of the shader compile results, asked of the device.
- `IGraphicsDevice.SurfaceSharing` (`ISurfaceSharing`): whether the device exports, imports or copies shared surfaces,
  the back end's side of each surface it makes (`ISharedSurfaceImplementation`), and the producer of frames in memory
  of the process (`CreateHostMemoryProducer`).
- `SharedSurface.Sharing`: the back end's side of a shared surface.

### Changed

- `SharedSurface` and `SharedSurfaceProducer` are in Adamantium.Graphics (namespace `Adamantium.Graphics`), neutral: the
  Vulkan work of a shared surface is `VulkanSharedSurfaceImplementation`, inside the back end, as a texture's is
  `VulkanTextureImplementation`. Their members are as before, but for the Vulkan semaphores.
- `ISharedSurfaceProducer` and `ISharedSurfaceConsumer` are in Adamantium.Graphics.Core (namespace
  `Adamantium.Graphics.Core`), for the device to make a producer.
- `ShaderPrecompiler`, `ShaderCompileStats`, `ShaderBinaryCache`, `HostMemorySurfaceProducer` and
  `GraphicsDeviceExtension` are internal to Adamantium.Graphics.Vulkan.
- Vulkan's `GraphicsDeviceFactory` is the internal `VulkanDeviceFactory`; `WithVulkan()` gives it.

### Removed

- `SharedSurface.ProduceSemaphore` and `SharedSurface.ConsumeSemaphore`: a consumer gives a surface back by
  `LatchCopy`, a producer waits on it by `WaitConsumed`.
