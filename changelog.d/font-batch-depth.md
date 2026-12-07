### Added

- `FontRenderer.DrawBatch` takes the depth test and whether the glyphs write depth, as `DrawLayoutDirect` does: text of
  2D controls drawn into a 3D scene is hidden by what the scene drew nearer. The defaults keep the draw as it was.
