### Added

- A processor derived from `ForwardPlusRenderingProcessor` that draws a sky of its own gives it as `SkyLight`:
  physically based surfaces take their light and reflections from it, as from a skybox, and follow it as it changes. Its
  `SkyExposure` adds stops to the scene's exposure, as an eye gets used to a dusk.

### Fixed

- The grid, the floor and the axes look the same at any exposure of a scene in high dynamic range.
