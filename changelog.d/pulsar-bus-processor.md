### Added

- `AudioEngine.SetProcessor(BusId, IBusProcessor)` gives a bus a processor of its own, and `null` takes it away. Each
  block, on the output thread, it is given in an `AudioBlock` what was mixed into the bus, before the bus's volume, to
  change in place: silence when nothing played, so what it makes of its own is heard too. A bus paused is turned down
  over a block and its processor is then held until the bus goes on; under another bus's solo it is turned down and
  goes on working. A removed bus lets go of it. It should neither wait, allocate nor call the engine.
- `AudioEngine.ProcessorProblem` says why a bus processor last threw: one that throws is taken off its bus, which plays
  on without it.

### Changed

- A paused bus, and one under another bus's solo, is turned down over a block with its voices, as a muted one is.
