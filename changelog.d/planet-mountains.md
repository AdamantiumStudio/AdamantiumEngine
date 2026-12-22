### Added

- `CellStreamer.UpdatesBetweenReleases`: how many updates pass between looks for cells no one wants any more.

### Changed

- `CellStreamer` puts in order only the cells it asks for next, and looks for cells a little finer or coarser than the
  chosen ones only when it holds some no one wants.
