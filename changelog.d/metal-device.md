### Added

- `Adamantium.Graphics.Metal`, a back end for Macs with Metal 4 (macOS 26 and later), on the bindings of
  `Adamantium.Metal`: devices, buffers, textures, effects of vertex, pixel and compute shaders, rendering into textures,
  copies, and frames shown in a window through its `CAMetalLayer`. It has no tessellation, mesh shaders, recorded
  commands, Y'CbCr textures or shared surfaces, and says so when asked for them. `SampleMask` has no counterpart in Metal
  and changes nothing.
- `GraphicsDeviceFactoryBuilder.WithMetalBackend()`. `WithPlatformBackends()` takes Vulkan on a Mac as before.
- Effects are compiled to the Metal Shading Language: `Metal` in `AdamantiumShaderTargets` and `EffectTargets.Metal`,
  beside or instead of SPIR-V. The source sees `ADAMANTIUM_METAL`; hull, domain and mesh shaders, which Metal does not
  have here, are hidden from it by that name.
- `EffectData.Shader.GroupSize`, how many threads a group of a compute shader is.
