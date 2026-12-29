### Added

- Pulsar: what a player shows of a station. `AudioPlayback.Buffered` - what came and was not played yet, which plays
  on through a drop; `AudioPlayback.ReconnectAttempt` and `ReconnectAttempts` - the try of connecting again a dropped
  station is at, raised by `StateChanged`; `SoundInfo.ReadAsync(Uri)` - what a station is (codec, format, name, bitrate),
  connected to for as long as its first frame takes, for a list of stations before they play.

### Changed

- Pulsar: `AudioPlayback.Problem` is an `AudioPlaybackProblem` - the station could not be reached, sends AAC, is a
  list of addresses, sends no sound, was lost, changed its format, or no voice was spare - for a player to say in its
  own words; what the network or the decoder said is `AudioPlayback.ProblemDetail`.
