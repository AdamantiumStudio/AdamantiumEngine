### Added

- `ComponentFields` is public: it moves a component's fields to text and back, as a scene file keeps them, for code that
  moves a component between processes. `ComponentFields.ListProperties` lists the fields, those a null value leaves out
  of the text among them.
- `Universe.IsDrawingOnThisThread`: whether the calling thread is inside the universe's drawing.
- A game started by `UniverseHost` is among its scene's satellites (`GameRun`), so code that edits the game between its
  frames can tell the game's services of the edit.

### Fixed

- A tool replaced in the middle of a drag threw a `NullReferenceException`. Now the drag ends there, and what it changed is
  told as an edit. A processor is told it is detached while it still has its service, as it is told once attached.
- `DrawAtBreakpoint` asked on the held thread itself - by a debugger's evaluation - while that thread was held inside the
  universe's drawing drew a frame inside that one. Now it draws nothing there.
