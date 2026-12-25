### Fixed

- The select tool's frame starts on an entity too: a press on one the tool does not drag selects it once let go, and
  draws a frame once the pointer moves away. Where one entity filled the view - the ground - no frame could be drawn.
- The select tool's frame let go outside the view takes what it held at once: it stayed drawn, and was taken only when
  the pointer came back over the view, to where it came back. `PointerTool.EndGesture` ends a tool's own gesture there.
- A line that changes every frame holds one geometry in the tools' overlay: each change made another, held for as
  long as a mesh not drawn is.
