### Added

- A voice can go to two buses beside its own: `VoiceSettings.Sends` as it begins, `AudioEngine.SetSends` as it plays.
  It is sent by its own volume, not turned down by its distance: what a room's reverberation is fed by.
- `AudioProcessor.SendsOf`: a processor inheriting it says which buses a source's sound goes to as well, from its first
  sample on.
- `Attenuation.GainAt` is public, and `AudioProcessor.AttenuationOf` gives a source's.
