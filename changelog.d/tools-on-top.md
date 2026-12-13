### Added

- `ToolsProcessor.DrawOnTop`: a tool can draw over everything in an output's frame, the scene's controls too. A
  `ToolsTopProcessor`, attached by the `ToolsOverlayProcessor` beside itself, draws it last in the frame.
- `ITopLayer` (Adamantium.Multiverse.Input): what a universe draws over everything on its outputs answers first whether
  it covers a point of an output. There the scene's controls leave the pointer to it. `ToolsService` is one, asking its
  tools' `ToolsProcessor.IsOnTopAt`; the orientation cube covers its corner on a camera it turns. It is found as a
  service of the world (`EntityWorld.GetServices<ITopLayer>()`).

### Changed

- The orientation cube and the selection frame being dragged draw on top: a scene's controls drawn after the tools no
  longer cover them.
