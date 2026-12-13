### Added

- `ToolsProcessor.DrawOnTop`: a tool can draw over everything in an output's frame, the scene's controls too. A
  `ToolsTopProcessor`, attached by the `ToolsOverlayProcessor` beside itself, draws it last in the frame.

### Changed

- The orientation cube draws on top: a scene's controls drawn after the tools no longer cover it.
