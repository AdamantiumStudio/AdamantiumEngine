### Added

- `ControlsPlace`: the child entity a plate of the scene's controls stands at. A model's edits keep where it stands
  (`PartEdits.ControlsPlaces`), and loading the model stands it there again.
- `IControlsPicking`: the entities that the plates over a universe's outputs stand for. The tools choose a plate by a
  frame, as they choose any entity, and by a click under a tool that moves, turns or scales (`PointerTool.Transforms`);
  under the select tool a click on a plate presses its controls.
- `PickRay.Pixel` and `Observatory.IsKeyHeld`.

### Changed

- `PickRay`'s constructor takes the pixel the ray goes through.
