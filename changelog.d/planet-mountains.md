### Added

- `CellStreamer.UpdatesBetweenReleases`: how many updates pass between looks for cells no one wants any more.

### Changed

- `CellStreamer` puts in order only the cells it asks for next, and looks for cells a little finer or coarser than the
  chosen ones only when it holds some no one wants.
- A universe on its own loop evens out its frames' times: it runs a few frames at once and then waits for them to be
  shown, so what moves by them - a camera zooming - went in jerks while the frames were shown at an even pace.
