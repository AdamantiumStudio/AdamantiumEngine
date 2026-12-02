### Added

- `AudioPlayer` plays a list of sound files and internet radio stations as a player does: play and pause, stop, the
  previous and the next, repeat and shuffle, the position and the volume. It needs no view, so the list goes on to the
  next track while nothing shows the player. It reads what each track is and says what went wrong with a track or a
  station. It is written with `Adamantium.MVVM`, which Pulsar now references: its properties notify their changes, and
  play or pause, stop, previous, next and repeat are also commands, whose `CanExecute` says whether each can be done
  now. `AudioTrack` and `AudioRepeat` came with it from the Adamantium UI audio library.

### Fixed

These were in the UI control's list logic and are fixed in `AudioPlayer`:

- The player goes on from the place in the list it plays, not from the first place of its track. A track listed twice is
  played at each place, and with Repeat off the list ends after the last.
- After the track playing is taken off, taking off the track that took its place too no longer stops the list: it goes
  on from the next.
- A shuffled list keeps its order as tracks are added or taken off. New tracks go among those still to play, so tracks
  already played do not come again.
