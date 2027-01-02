### Added

- An effect can mark what changed its look where it stands, such as water with waves on it, with how much of the frame it
  takes, in the motion drawn for `AntiAliasing.Temporal`: the frames before left a fine pattern of dots on it.
- `IBuffer.GetData` fills a span, from an offset in the buffer on.
- `Entity.IsBeingWorkedOut` and `UniverseChangedEventArgs.IsWorkedOut`: a change of values worked out from others, such
  as a sun turned by the hour, is shown anew but is told from an edit of the scene.

### Fixed

- `AntiAliasing.Temporal` leaves no pattern of dots where light grows smoothly, as over clouds or a far sea, while the
  picture stands.
- Looking up a texture's number in the Metal backend allocates nothing.
- A camera behind something that stands changes nothing in its scene: each frame it was set to its place and back, and
  the world was told of a change twice.
- `CellStreamer` allocates next to nothing while its observers stand still: it made its sets of cells anew each frame.
