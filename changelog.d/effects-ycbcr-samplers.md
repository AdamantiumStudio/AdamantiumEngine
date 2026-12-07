### Added

- Effects read a texture with a sampler of its own (Slang `Sampler2D`, `EffectParameterType.TextureWithSampler`): the
  sampler is fixed in the shaders, as Vulkan asks of a Y'CbCr one, on descriptor sets and on the descriptor heap alike.
- Y'CbCr textures are turned to RGB as they are sampled: a texture made with a `YCbCrConversion`
  (`TextureDescription.YCbCrConversion`, `ITexture.YCbCrConversion`) - its format, `YCbCrMatrix` and `YCbCrRange` - is
  read through a texture-with-sampler parameter as RGB. The shaders of a pass are made once for each conversion the
  textures bound to it have.
- `SurfaceFormat.G8B8R8TwoPlane420.UNorm` (NV12) and `SurfaceFormat.PlaneCount`; a texture of NV12 is made from its
  pixels as they lie in memory, Y' rows then CbCr rows.
- `GraphicsAdapter.SupportsYCbCrConversion`; the device turns the samplerYcbcrConversion feature on where it has it.
