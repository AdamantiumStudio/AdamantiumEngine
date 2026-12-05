### Added

- `ISceneLightDrawing`: an entity service of the world that draws something its own way into the scene's light - the
  high-range target `ForwardPlusRenderingProcessor` lights its scene in - after the opaque surfaces and before the
  see-through ones, ahead of the tone mapping. Every scene drawing of the world draws it, an editor's and a game's alike.
- `MeshData.IsDrawn`: off, the scene's drawing leaves the mesh out while it is still picked by - for what draws its
  surface its own way.
