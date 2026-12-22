### Added

- A camera locked behind its subject and turned round it in a game can be kept where it was turned - to watch a vehicle
  from the side as it drives - and brought back behind on demand: `Camera.ReturnsOnItsOwn` switches its swing back
  on and off - after `ReturnDelay` of its subject going along, never while it stands -, the B key toggles it, and
  `Camera.ReturnBehind`, the V key, swings it back now.

### Fixed

- A camera locked behind its subject goes round it level from the stick and the keys, as a drag turns it, and looks down
  on it or up at it no steeper than 85 degrees.
- Entity icons and handles face a camera locked behind what it follows.
- A scene being played shows no selection outline and no icons; both come back once it stops.
