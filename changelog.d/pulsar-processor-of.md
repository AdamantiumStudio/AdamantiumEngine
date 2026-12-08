### Added

- `AudioEngine.ProcessorOf(BusId)` says which processor is on a bus, as last set: null for none, for one taken off for
  throwing, and for a bus that is gone. Something that set its processor on a bus can tell whether it is still there.

### Changed

- A processor is on one bus at a time: set on another, it leaves the one it was on - a bus still fading out as it is
  removed too -, so it is never given two buses' sound in one block.
