### Added

- `Adamantium.Graphics.Metal`, a back end for Macs with Metal 4 (macOS 26 and later), on the bindings of
  `Adamantium.Metal`: devices, buffers, textures, effects of vertex, pixel and compute shaders, rendering into textures,
  copies, frames shown in a window through its `CAMetalLayer`, and surfaces shared within a main device, as a scene's
  frames are with the panel that shows them. It has no tessellation, mesh shaders, recorded commands, Y'CbCr textures or
  surfaces shared with other processes and APIs, and says so when asked for them. `SampleMask` has no counterpart in Metal
  and changes nothing.
- Effects need nothing of their own for Metal: it is given the SPIR-V that Vulkan is, and SPIRV-Cross translates it as an
  effect is loaded. As on Vulkan's descriptor sets, a texture array of no length needs a set of its own.
- `GraphicsDeviceFactoryBuilder.WithMetalBackend()`. `WithPlatformBackends()` takes Vulkan on a Mac as before.
