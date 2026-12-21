### Added

- `PixelFormat`, in Adamantium.Imaging: a pixel's format with no graphics API behind it. Its names and numbers are
  Vulkan's, so a back end converts it by a cast.
- `SurfaceFormatInVulkan` (`VulkanFormat()`, `ToSurfaceFormat()`): the conversions the Vulkan back end makes between
  `SurfaceFormat` and Vulkan's `Format`.
- `SurfaceFormat.SizeInBytesOf(width, height)`: the bytes an image of the format takes, in whole blocks.

### Changed

- `SurfaceFormat.Value` is a `PixelFormat`, and `SurfaceFormat` converts to and from it. So do `ImageDescription.Format`,
  `PixelBuffer.Format`, `VertexInputElementAttribute.Format`, `RemoteSurface.Format` (the same number on the wire), the
  formats `PresentationParameters` and `UniverseOutputDescription` take, and the values of `DepthFormat`.
- `IRawBitmap.PixelFormat` is `Format`, in every bitmap and image that has it, and so are
  `UniverseOutputDescription.PixelFormat` and `UniverseOutput.PixelFormat`: `PixelFormat` names the enum.
- A format's size is read from its name, not from a table: BC2 and BC3 blocks are 128 bits, not 64;
  `D32_SFLOAT_S8_UINT` is 40 bits, not 24; formats the table lacked have their sizes, and a number with no format named
  has none.

### Fixed

- `Texture.TotalSizeInBytes` and the buffer `CopyIntoTexture` asks for count a compressed texture in whole blocks, not
  a block per texel.

### Removed

- `SurfaceFormat`'s implicit conversions with Vulkan's `Format`, and Adamantium.Imaging's reference to Adamantium.Vulkan.
