### Added

- `ISceneLightDrawing`: an entity service of the world that draws something its own way into the scene's light - the
  high-range target `ForwardPlusRenderingProcessor` lights its scene in - after the opaque surfaces and before the
  see-through ones, ahead of the tone mapping. Every scene drawing of the world draws it, an editor's and a game's alike,
  readying it first outside rendering (`PrepareSceneLight`). It is handed the depth the scene's opaque surfaces left,
  one sample a pixel, for its shaders to read (`sceneDepth`) - without the editor's lines.
- `IGraphicsDevice.CopyDepthBuffer`: the depth drawn so far copied into a texture of one sample - resolved to the first
  of many - left for a shader to read; `Texture.GetDepthTexture` is a depth-and-stencil image's depth alone, as a
  shader samples it. Depth buffers can be copied from.
- `IGraphicsDevice.UploadFrameTexture`: writes regions of a texture - every mip level of it, if given - in the frame,
  from its upload pages on the current command buffer, with no wait: for what changes every frame. A region updated
  leaves the rest of the texture as it was, whatever layout it was in.
- `MeshData.IsDrawn`: off, the scene's drawing leaves the mesh out while it is still picked by - for what draws its
  surface its own way; a scene's screenshot still shows it as its plain mesh.
- `SurfaceFormat.IsCompressed`: whether a format keeps its texels in blocks.

### Fixed

- Regions written into a compressed texture are refused, not copied as if each texel stood alone.
