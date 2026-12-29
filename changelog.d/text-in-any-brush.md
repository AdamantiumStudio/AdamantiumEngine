### Added

- `TextAttributes.Paint`: what fills a stretch of text where one color does not, such as a UI's gradient. The layout only
  carries it, for the caller to fill the glyphs' outlines with; the letters themselves are drawn in no color then, their
  shadow, glow and outline as ever. A line under such text hands it on (`TextAdornment.Paint`).
- `Includes/InkCoverage.fxh`: the curve text's edges blend by, moved out of `FontEffect.fx`, for an effect that fills
  letters its own way and wants them as heavy as the rest. `IGraphicsDevice.TextEdges` gives what it is set by.
