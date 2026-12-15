### Added

- `ControlsPlace`: the child entity a plate of the scene's controls stands at. A model's edits keep where it stands
  (`PartEdits.ControlsPlaces`), and loading the model stands it there again.
- `IControlsPicking`: the entities that the plates over a universe's outputs stand for. The tools choose a plate by a
  click and by a frame, as they choose any entity. Over a plate the tools take the press, and with Alt held the plate's
  controls take it.
- `PickRay.Pixel` and `Observatory.IsKeyHeld`.

### Changed

- `PickRay`'s constructor takes the pixel the ray goes through.
