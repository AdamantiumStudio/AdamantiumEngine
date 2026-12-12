### Added

- `DepthStencilBuffer.NewReadable`: a depth buffer of one sample made to be read - resolved or copied into, its depth
  alone sampled by shaders through `IDepthStencilBuffer.DepthTexture`.
- `IGraphicsDevice.CopyDepthBuffer`: the depth drawn so far into a readable depth buffer, left for a shader to read.
  Of one sample it is copied; of many, the first sample is resolved into it as the frame's rendering ends, asked for
  before the rendering begins (`IGraphicsDevice.ResolveDepthInto`). Depth buffers can be copied from.
- `IGraphicsDevice.UploadFrameTexture`: writes regions of a texture - every mip level of it, if given - in the frame,
  from its upload pages on the current command buffer, with no wait: for what changes every frame. A region updated
  leaves the rest of the texture as it was, whatever layout it was in.
- `MeshData.IsDrawn`: off, the scene's drawing leaves the mesh out while it is still picked by - for what draws its
  surface its own way; a scene's screenshot still shows it as its plain mesh.
- `SurfaceFormat.IsCompressed`: whether a format keeps its texels in blocks.

### Fixed

- Regions written into a compressed texture are refused, not copied as if each texel stood alone.
