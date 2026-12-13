### Fixed

- Text inside an element turned in depth is cut where its clip shows: `FontEffect` reads a clip slot marked as cut on
  its owner's plane, the UI's layout for such slots, and cuts there instead of by a box on the screen.
