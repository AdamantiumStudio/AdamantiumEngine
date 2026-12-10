### Added

- `EntityManager.ComponentsChanged`: a component of an entity of the world added, removed or replaced, said once for the
  world, on the thread that changed it - for whatever finds entities by their components, as the scene's plates do. The
  arguments are made only when someone listens.
