### Fixed

- The wireframe views show a mesh's lines on a Mac, not its whole surface filled in their color: where the card draws no
  triangle as its edges (`IMainGraphicsDevice.IsFillModeNonSolidEnabled`), `RenderGeometry` draws the edges as lines, and
  they lie in front of the surface they are drawn over by `ForwardPlusRenderingProcessor.WireTowardEye`, as a depth bias
  moves no lines.

### Added

- `Mesh.GatherTriangles(topology, indices, pointCount)`: the triangles indices make, without a mesh.
- `Includes/TowardEye.fxh`: a position drawn a share of its distance nearer the eye.
