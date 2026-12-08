### Added

- Pulsar: `AudioEngineSettings.StreamThreads` (4 by default), how many threads read streamed sounds ahead of their
  voices. Each thread reads a part of one sound at a time, so a storage that is slow to answer holds up only its own
  sound, and the others keep playing.
- Pulsar: `AudioEngine.IsBuffering(VoiceId)` says whether a streamed voice is waiting in silence for its sound to be
  read: for its first part, or since it ran dry.
- Pulsar: `AudioPlaybackState.Buffering`. A playback whose sound is waiting goes to it, raising `StateChanged`, and goes
  back to `Playing` as the sound comes. `AudioPlayer.IsPlaying` stays true while it is buffering.
