### Added

- Input method composition in a universe: `InputType.CompositionStarted`, `CompositionChanged` and `CompositionEnded`
  come in the keyboard events, in order with the keys and text. `KeyboardInput` carries the composed `Text`, its
  `CursorPosition` and `IsShownBySystem`. The game's typed text stays only what was committed.
- `UniverseOutput.InputMethodCaret` (the focused text's caret, in the output's pixels) and
  `UniverseOutput.IsInputMethodEnabled` (off while a password is typed), set by what takes text in the universe and
  shown by the output's host. A remote host tells its viewer both (`IUniverseViewer.ShowInputMethodCaret`,
  `EnableInputMethod`).
