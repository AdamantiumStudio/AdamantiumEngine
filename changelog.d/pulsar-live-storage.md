### Added

- `ISoundStorage.IsLive`: a storage whose sound goes on as long as it is read - a live stream's - says so, and
  `StreamedSound.Open` and `AudioPlayback.Open` stream it of no length, as a station's sound: a voice of it waits where
  its decoder has nothing yet, and plays on once more comes; it is sought by its decoder. `AudioPlayback` and
  `SoundInfo.Read` say it is live (`SoundInfo.IsLive`) and of no length - its stream, which may go only forward, is not
  asked its length -, and it has no waveform.
