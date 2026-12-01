### Added

- `AudioPlayer` plays a list of sound files and internet radio stations as a player does: play and pause, stop, the
  previous and the next, repeat and shuffle, the position and the volume. It needs no view, so the list goes on to the
  next track while nothing shows the player. It reads what each track is, says what went wrong with a track or a station,
  and reports every change through `INotifyPropertyChanged`. `AudioTrack` and `AudioRepeat` came with it from the
  Adamantium UI audio library.
