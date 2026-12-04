### Added

- `ISoundStorage.IsLive`: a storage whose sound goes on as long as it is read - a live stream's - says so, and
  `StreamedSound.Open` and `AudioPlayback.Open` stream it of no length, as a station's sound: a voice of it waits where
  its decoder has nothing yet, and plays on once more comes. `AudioPlayback` says it is live (`SoundInfo.IsLive`), of
  no length, and with no waveform.
