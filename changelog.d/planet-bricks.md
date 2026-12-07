### Added

- `CellKey.Face`: the face of the space a streamed cell lies on - one of a cube's six for a sphere cut on a cube, such
  as a planet's. It is nought for a partition of one face, and a key made without it is on face nought as before.
- A camera may have no far plane: `ZFar` of `float.PositiveInfinity` takes it to infinity, where reversed depth puts it
  on nought, so nothing is cut however far - a planet across, a star beyond it.
- `VerticalRange` is public: a partition of its own - a planet's - keeps its cells' heights in it, as the square's tree
  does.

### Changed

- The camera a universe gives each output - an editor's view among them - has no far plane: it cut everything farther
  than 1000 km.
