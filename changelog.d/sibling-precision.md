### Fixed

- Entities under one owner far from the world's origin - the pieces of a planet on its orbit - are placed against the
  camera from their owner's place, not each by its own subtraction: two that touch are no longer drawn with a gap
  twelve times wider than near the origin (`TransformMetaData.RelativeWorld`).
