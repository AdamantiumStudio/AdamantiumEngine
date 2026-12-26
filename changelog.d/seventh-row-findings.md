### Added

- Pulsar plays in a browser: `AudioOutput.CreateDefault` gives an output by the Web Audio API there, so `AudioPlayback`,
  `AudioPlayer` and an `AudioEngine` started on it are heard on a page. A browser lets a page sound only once the user
  has pressed something on it; until then the output is `Silent` and says so.
- Stations play in a browser too, over https and where the station lets pages of other sites read it (CORS), as most do;
  one that does not ends with `AudioPlaybackProblem.Unreachable`. The song's title is heard of where the station lets a
  page ask for it, and always of an Ogg station.
- `AudioEngineSettings.StreamThreads` may be 0: streamed sounds are read on the output's thread as it needs them, as
  always in a browser, which has no threads.

### Changed

- A station playing holds no thread of its own: it is read as it comes.

### Fixed

- An Ogg station that ends each song by a page of no packets, as some send them, broke off and connected again at every
  song. Such a page is passed by now, in files too.
