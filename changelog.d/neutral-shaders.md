### Added

- `IEffectPassShaders`: the shaders of an effect pass a device makes for the pass's data, which the cache shares.
- `EffectData.Pass.CountTexturesWithSamplers` counts the textures with samplers a pass reads.

### Changed

- The effect pass shader cache is the engine's own `EffectPassShaderCache` in `Adamantium.Graphics.Core`: it takes an
  `IGraphicsDevice`, which makes the shaders through the new `IGraphicsDevice.CreateEffectPassShaders`, and
  `IEffectPassShaderCache` has `Acquire` and `Release`. `IGraphicsDeviceFactory.CreateEffectPassShaderCache` takes the
  device that makes the shaders, and only the main device asks it for one.
- `VulkanGraphicsDevice` and `EffectPass` are internal: everything outside the Vulkan back end works through
  `IGraphicsDevice` and `IEffectPass`.

### Removed

- `IGraphicsDevice.CreateShader`, `DestroyShader`, `BindShader` and `BindShaders`, which took Vulkan's shader objects and
  nothing called: an effect pass makes and binds its shaders, the way each back end does it.

### Fixed

- A pass whose shaders could not be made no longer stays in the effect pass shader cache as an empty entry, holding
  its data after a reload replaced it.
