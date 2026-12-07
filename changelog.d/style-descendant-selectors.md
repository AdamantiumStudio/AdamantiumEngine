### Fixed

- A space in a style's selector means "inside": `PrintDialog Button.Link` is a `Button.Link` with a `PrintDialog`
  somewhere above it, in the logical tree or, where an element has no logical parent, the visual one. The space split
  the selector as a comma does, so such a style held for every `Button.Link` and for the `PrintDialog` itself. A comma
  still lists alternatives; a selector with ancestors cannot be one of them. A style that names ancestors is matched
  per element, never from the per-type cache, and wins over one as specific by type that does not; a subtree built
  before it is put under such an ancestor is styled again.
