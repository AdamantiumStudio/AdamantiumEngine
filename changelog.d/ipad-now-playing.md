### Added

- Pulsar: `AudioPlayer.HasSystemControls` - on iOS the system shows what plays on the lock screen and in the Control
  Center, and plays, pauses, seeks and goes to the next track or the previous one from there and from headphones.
- Pulsar: on iOS an `AudioPlayer` pauses when the headphones it is heard in are taken away, and goes on after a call
  that interrupted it.

### Changed

- Pulsar: on iOS an `AudioPlayback` runs its device only while something plays, for the system to tell a paused
  application from one that plays.
