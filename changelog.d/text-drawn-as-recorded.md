### Added

- `TextLayout.Laid` and `TextLayout.BuildGlyphRun(device, window, laid)`: the glyphs of a text as it was laid out at
  one moment, whatever the layout has been laid out to since. A frame recorded on one thread and drawn on another
  draws the text it recorded, not the one being measured for the next frame.
