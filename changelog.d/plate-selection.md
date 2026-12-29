### Added

- `ControlsPlace`: the child entity a plate of the scene's controls stands at. A model's edits keep where it stands
  (`PartEdits.ControlsPlaces`), and loading the model stands it there again.
- `IControlsPicking`: the entities that the plates over a universe's outputs stand for. The tools choose a plate by a
  frame, as they choose any entity, and by a click under a tool that moves, turns or scales (`PointerTool.Transforms`);
  under the select tool a click on a plate presses its controls.
- `HandleAxes` and `PointerTool.HandleAxes`: the move and rotation handles stand along the world's axes, the
  target's own or the view's.
- `PickRay.Pixel` and `Observatory.IsKeyHeld`.

### Changed

- The handles of the pointer tools are drawn on top, over the scene's controls, and a handle over a plate takes the
  press there (`PointerTool.IsOnTopAt`).
- `PickRay`'s constructor takes the pixel the ray goes through.
