### Fixed

- `CastShape` of a shape that starts in a mesh or a height field shows the way out of the ground, by the face of the
  triangle nearest the shape's center. It told of any triangle the shape was in, whose own shortest way out may lead
  aside or down.
