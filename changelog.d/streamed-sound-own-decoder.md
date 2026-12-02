### Added

- `ISoundStorage.OpenDecoder(Stream)` says what reads the samples of the stream the storage opened: a sound file's
  decoder by default, as before. A storage whose sound is contained in a file of another kind - one track of several -
  gives a decoder of its own, and `StreamedSound`, `AudioPlayback`, `SoundInfo` and the waveform read it through that.
