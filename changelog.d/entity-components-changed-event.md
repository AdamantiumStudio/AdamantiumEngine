### Added

- `EntityManager.ComponentsChanged`: a component of an entity of the world added, removed or replaced, said once for the
  world, on the thread that changed it - for whatever finds entities by their components, as the scene's plates do. The
  arguments are made only when someone listens.
- `EntityManager.IsInGroup`: whether an entity is of a named group, read under the lock the groups change under, from
  any thread.

### Fixed

- `EntityGroup.Add` of several entities said the whole group had been added; it says the entities it took, and nothing
  when it took none.
