### Added

- The scene's controls stand by `HorizontalAlignment` and `VerticalAlignment` of the UI's base, as in 2D: each places
  itself in the room its parent gives it - at an edge, in the middle, or stretched over it (the default); a stretched
  control with a `Width` or `Height` of its own stands at the start. A root stands so against its entity's point: to
  the right of it, centered on it, to the left of it; below, centered, above - stretched, centered above it, as before.

### Changed

- `StackPanel3D` no longer centers its children: it gives each a band across the panel, and the child stands in it
  by its alignment - stretched, at the start, by default. A name meant to stand in the middle over a bar says
  `HorizontalAlignment="Center"`. `Border3D` gives its child the room within its padding the same way.
- A size of its own is kept even past the room it is given, where 2D cuts it to the room; an icon draws at its own
  size at the start of its room, however it is stretched.
- `IUIComponent3D` has `HorizontalAlignment`, `VerticalAlignment` and `Arrange(RectangleF slot)`, which places the
  control in the room it is given rather than filling it.
