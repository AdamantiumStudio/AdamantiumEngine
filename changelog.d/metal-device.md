### Added

- `Adamantium.Graphics.Metal`, a back end for Macs with Metal 4 (macOS 26 and later), on the bindings of
  `Adamantium.Metal`: devices, buffers, textures, effects of vertex, task, mesh, pixel and compute shaders, rendering
  into textures, copies, frames shown in a window through its `CAMetalLayer`, and surfaces shared within a main device,
  as a scene's frames are with the panel that shows them. It has no tessellation, which Metal 4 lacks, recorded commands
  or surfaces shared through handles, and says so when asked for them. `SampleMask` has no counterpart in Metal and
  changes nothing.
- Mesh shaders on a Mac run through Metal alone: Vulkan there has none. Without a task shader, one `DrawMeshTasks`
  launches as many groups as the card allows, 1024 on an M1 or M2 by Apple's tables; more are refused.
- Video and web pages on Metal: textures of NV12 with a `YCbCrConversion`, sampled as RGB, and
  `SharedSurface.CopyFrom` of an `IOSurface` of BGRA or NV12, named by the new `SharedHandleType.IOSurface`. The color
  of NV12 is taken midway between two pixels, half a pixel from where Vulkan takes it.
- Effects need nothing of their own for Metal: it is given the SPIR-V that Vulkan is, and SPIRV-Cross translates it as an
  effect is loaded. As on Vulkan's descriptor sets, a texture array of no length needs a set of its own.
- `GraphicsDeviceFactoryBuilder.WithMetalBackend()`. `WithPlatformBackends()` takes Vulkan on a Mac as before.

### Fixed

- `SharedSurface.CopyFrom` on Vulkan throws `NotSupportedException` for a handle the device takes no pictures by, as any
  on Linux and macOS. It ended the process there.
