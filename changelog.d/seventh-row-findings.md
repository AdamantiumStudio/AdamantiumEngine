### Added

- Pulsar plays in a browser: `AudioOutput.CreateDefault` gives an output by the Web Audio API there, so `AudioPlayback`,
  `AudioPlayer` and an `AudioEngine` started on it are heard on a page. A browser lets a page sound only once the user
  has pressed something on it; until then the output is `Silent` and says so. Stations are not played there yet: opening
  one ends with `AudioPlaybackProblem.Unreachable`.
- `AudioEngineSettings.StreamThreads` may be 0: streamed sounds are read on the output's thread as it needs them, as
  always in a browser, which has no threads.
