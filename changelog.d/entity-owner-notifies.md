### Changed

- `Entity.Owner` raises `PropertyChanged` like the entity's other properties, so a binding to it follows the entity
  being hung under another entity and taken off again.
