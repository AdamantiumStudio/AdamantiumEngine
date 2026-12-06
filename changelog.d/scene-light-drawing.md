### Added

- `ISceneLightDrawing`: an entity service of the world that draws something its own way into the scene's light - the
  high-range target `ForwardPlusRenderingProcessor` lights its scene in - after the opaque surfaces and before the
  see-through ones, ahead of the tone mapping. Every scene drawing of the world draws it, an editor's and a game's alike,
  readying it first outside rendering (`PrepareSceneLight`). It is handed the depth the scene's opaque surfaces left,
  one sample a pixel, for its shaders to read (`sceneDepth`) - without the editor's lines. Told to let go of what it
  holds on a device once the scene's drawing there is over - the window closed, or its output moved to another device
  (`ReleaseDevice`).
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
