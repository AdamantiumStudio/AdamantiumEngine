### Added

- `GlyphEffect.Paint`: what the caller fills the range with itself, as `TextAttributes.Paint` does a stretch of text.

### Fixed

- An underline, or another line drawn with text, ends with the last word of a line: it ran on under the space the line is
  broken at.
