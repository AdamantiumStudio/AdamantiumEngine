### Added

- `ShaderStages`, `ShaderDescription` and `IShader`: a shader described, made and bound in the engine's own types.
  `ShaderStages` takes Vulkan's values, so a plain cast converts it.
- `IEffectPassShaders`: the shaders of an effect pass a device makes for the pass's data, which the cache shares.
- `EffectData.Pass.CountTexturesWithSamplers` counts the textures with samplers a pass reads.

### Fixed

- A pass whose shaders could not be made no longer stays in the effect pass shader cache as an empty entry, holding
  its data after a reload replaced it.

### Changed

- `IGraphicsDevice.CreateShader`, `DestroyShader`, `BindShader` and `BindShaders` take `ShaderDescription`, `IShader`
  and `ShaderStages` instead of Vulkan's `ShaderCreateInfoEXT`, `ShaderEXT` and `ShaderStageFlagBits`. `BindShaders`
  refuses stages and shaders of different counts. A device only
  binds and destroys the shaders it made itself, and destroys those still left when it is disposed.
- The effect pass shader cache is the engine's own `EffectPassShaderCache` in `Adamantium.Graphics.Core`: it takes an
  `IGraphicsDevice`, which makes the shaders through the new `IGraphicsDevice.CreateEffectPassShaders`, and
  `IEffectPassShaderCache` has `Acquire` and `Release`. `IGraphicsDeviceFactory.CreateEffectPassShaderCache` takes the
  device that makes the shaders, and only the main device asks it for one.
