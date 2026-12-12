### Changed

- **The wheel is taken apart from the pointer.** `InputWormhole.TakePointer()` takes the buttons, clicks and motion only.
  `TakeWheel()` (`IsWheelTaken`) takes the wheel for the frame, for when what is shown over the scene used it. Gestures
  of fingers are no longer taken: the scene's controls do not get them, so a pinch or a pan over them stays the
  camera's.
