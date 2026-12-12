### Added

- **What is shown over the scene reads the pointer first.** `IInputOverlay`, a satellite of the universe, reads the
  outputs' pointer events each frame right after the input comes in, before the universe's actions and services.
  `InputWormhole.TakePointer()` gives it an output's pointer for the frame (`IsPointerTaken`). While taken, the buttons,
  clicks, wheel, raw motion and gestures read as nothing, so the game, the camera and the tools leave the pointer
  alone. The events and the pointer's position stay as they are.
- `InputWormhole.IsPointerHeld`: whether the universe holds the pointer (`HoldPointer`).
- `ToolsService.IsPointerTaken` starts each frame as the pointer output's `IsPointerTaken`. The tools neither hover nor
  click what lies under the scene's controls.
