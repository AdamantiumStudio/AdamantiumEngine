### Added

- Pulsar: `new AudioRecording(stream, encoding)` records any sound, not only a bus's: whatever plays it - a node of
  an audio graph - hands it its stereo frames by `Write` on the sound's thread, and the file is written on the
  recording's own thread until `Stop`, as `AudioEngine.Record` does for a bus. `AudioRecording.RecordsBus` tells a
  bus's recording, which its engine writes, from such a one.

### Changed

- Pulsar: `AudioRecording.Bus` is gone: a recording may be of no bus.
