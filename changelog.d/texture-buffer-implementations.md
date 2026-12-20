### Changed

- A texture and a buffer keep their classes and creators, and hold their image or memory on the device through
  `ITextureImplementation` and `IBufferImplementation`, which the device makes: the Vulkan code of every kind of texture
  is one `VulkanTextureImplementation`, of a buffer one `VulkanBufferImplementation`. `ITexture` gives its
  `Description` and no longer any Vulkan object (`GetImage`, `GetImageView`, `SetImageView`, `GetLevelView`, `Info`);
  `IBuffer` no longer gives `SharingMode` or `GetBuffer`, and a texture or buffer no longer turns into a Vulkan image,
  view, buffer or memory by itself.
- A cube's mip level, as `Texture.GetLevelTexture` gives it, is described as the array of six faces it is read as.

### Removed

- `Texture.CreateFrom` of a Vulkan image, `TextureExtensions.RecordLayoutTransition`, `Buffer.New` of a Vulkan buffer
  description, the `SharingMode` arguments of `Buffer.New` - a buffer was always exclusive - and the unused
  `BufferExtensions`.
