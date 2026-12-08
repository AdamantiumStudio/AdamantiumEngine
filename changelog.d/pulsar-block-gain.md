### Added

- `AudioBlock.StartGain`, `AudioBlock.EndGain` and `AudioBlock.GainAt(frame)`: a bus processor is told the gain its bus
  is played at over the block - the volume, 0 while muted, waiting, being removed or left out by another bus's solo,
  ramping as the bus does - so what the processor sends beyond the block can follow the bus's volume, mute and pause.
