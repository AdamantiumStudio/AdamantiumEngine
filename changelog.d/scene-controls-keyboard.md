### Added

- `InputWormhole.KeyboardEvents` gives the frame's keys and text in the order they came, as `KeyboardInput` with the new
  `InputType.Text`. A key let go as the output lost the keyboard comes as its `Up` too. `KeyboardInput` now carries the
  modifiers held, whether the system repeats the key, when it came, and `LayoutKey`: the key the keyboard's layout
  makes of it, as shortcuts read it, while `Key` stays its place on the keyboard.
- `InputWormhole.TakeKeyboard` takes the frame's keys and text for something laid over the output, such as a field of
  the scene's controls with the focus. `IsKeyDown`, `IsKeyPressed`, `IsKeyReleased` and `Text` then read nothing for
  the frame, so the game and the camera do not move as one types. `IsKeyboardTaken` says it.
