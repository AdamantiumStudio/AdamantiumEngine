### Added

- `EntityServiceManager.DrawsAtBreakpoint`: whether the frame drawn now is drawn where a debugger holds the game.
  `Universe.DrawAtBreakpoint` sets it while it draws, so a processor can draw what the game's last frame left - a
  scene's controls - without making anything of the game's anew on the drawing thread.
