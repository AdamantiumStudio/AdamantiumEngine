### Added

- A voice plays faster or slower at its own pitch: `VoiceSettings.Speed` and `AudioEngine.SetSpeed`, from 0.25 to 4,
  and `AudioPlayback.Speed` for a player. Its sound is laid in pieces of 40 ms half over one another, each taken where
  it best goes on from the one before (waveform-similarity overlap-add); its position is of what is heard. A station
  plays as it comes, at 1.
