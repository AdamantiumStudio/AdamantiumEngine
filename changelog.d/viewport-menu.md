### Added

- `SceneCapture.Capture` of chosen entities - and of what stands in them, each where it stands in the world - and
  `SceneBuilder.Add`, which adds a copy of a scene file's entries beside what stands in a scene, moved and under ids of
  its own: copying and pasting entities. A joint to an entity left out of the copy holds to that entity still.
- `IHasBounds`: a component that knows how big its entity is before, or without, any mesh of it. A camera jumping to the
  entity stands off by that size, whatever else stands in the entity.

### Changed

- A camera jumping to an entity that stands on a body (`IHasBounds`) on the side turned away from it no longer ends
  inside the body: it turns on its way and looks at the entity from over the body, straight down.

### Fixed

- A shape or a model standing in a scaled part of a model was written to the scene without the part's scale: read back,
  it had another size.
- A click on the orientation cube after a jump to an entity turned the camera about a point far from the entity - as many
  times its size away as the field of view has degrees - and the entity was lost from view. It turns about the entity; a
  camera that has gone elsewhere since turns where it stands. A jump and such a turn asked for together both get there.
