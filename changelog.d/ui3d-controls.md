### Added

- `Adamantium.UI3D`: controls shown in a scene over its entities, as components of them - `TextBlock`, `ProgressBar`,
  `IconPresenter` (a picture from the assets) and `Badge`. Each control measures itself (`MeasureOverride`), takes the
  room it is given (`ArrangeOverride`) and draws itself through `IDrawingContext` (`OnRender`) - rectangles, pictures,
  text - measuring with `ILayoutContext` (fonts, assets, pixels a point); a game adds a control of its own the same way.
  The controls of an entity stand one above another over its point moved by the first one's `Offset`, turned to the
  camera and as big on the screen however far they are, hidden by what stands in front of them unless the first one
  `ShowsThroughWalls`, not shown beyond its `FarthestDistance`, nor when the entity or one above it is not visible. A
  `Style` sets their font, colors and sizes in points. `ControlProcessor`, knowing none of them by its kind, measures,
  places and draws them after the scene: what they draw goes into a batch of rectangles and pictures at their entities'
  depths, so a nearer one covers a farther one, and a call of text for each font, size and color, allocating nothing a
  frame. A game's universe draws them.
- `FontRenderer.DrawLayoutDirect` takes how the glyphs are tested against the depth already drawn and whether they write
  their own; as before by default - always drawn, depth written.
