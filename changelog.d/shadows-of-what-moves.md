### Added

- `SceneIndex.TryGetMeshBox`: the box of an entity's mesh itself, with nothing to spare round it.

### Fixed

- What moved off the narrowest square of a directional light's shadows by maps was shaded in every other frame by where
  it had been, and flickered. A square is drawn anew as soon as a mesh in it has moved.
