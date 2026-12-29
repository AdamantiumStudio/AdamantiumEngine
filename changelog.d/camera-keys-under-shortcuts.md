### Added

- `InputActionMap.ShortcutModifiers`: the modifiers that make a key a shortcut of the application around the
  universe. While one is held, a key binding of the map that does not name it is not read.

### Fixed

- A view's camera moved back on Ctrl+S, looked back on Ctrl+C and returned on Ctrl+V and Ctrl+B: the camera's keys
  are not read while Control or the system key is held.
