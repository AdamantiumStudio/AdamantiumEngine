### Added

- A camera can be told how far it sees through what it is in - murky water, fog (`Camera.TellSight`,
  `Camera.SightDistance`): the nearest told in a frame is its sight the next, as with `TellSurface`. The wheel, the pan
  and the orbit take what lies past the sight, or nothing under the pointer, as standing where the sight ends - so a
  notch under water moves a share of the few metres one sees there, not of the way to a sea floor kilometres down.
