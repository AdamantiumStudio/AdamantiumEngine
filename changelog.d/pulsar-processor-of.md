### Added

- `AudioEngine.ProcessorOf(BusId)` says which processor is on a bus, as last set: null for none, for one taken off for
  throwing, and for a bus that is gone. Something that set its processor on a bus can tell whether it is still there.
