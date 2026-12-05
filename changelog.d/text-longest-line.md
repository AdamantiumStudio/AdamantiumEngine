### Added

- `TextLayout.LongestLineWidth`: the width the widest line of the text last laid out needs - from its start to its last
  letter, with its paragraph's indents and margins, whatever the alignment, no wider than the area. Laid out again to
  this width, the lines break where they did, so a wrapping block can stand as wide as its words. Text broken a
  paragraph at a time or set with a drop cap gives the width it was laid to; text wrapped through frames or a shape, 0.
