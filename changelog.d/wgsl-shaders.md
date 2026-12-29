### Added

- Effects compile to WGSL for WebGPU as well as to SPIR-V: `EffectTargets` (`Spirv`, `Wgsl` or both) on
  `EffectCompiler`, and the `AdamantiumShaderTargets` build property for the effects generator. Each shader then
  carries its WGSL in `EffectData.Shader.Wgsl`, compiled with `ADAMANTIUM_WGSL` defined. SPIR-V stays the default, and
  is compiled for reflection either way.
