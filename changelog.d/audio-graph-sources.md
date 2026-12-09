### Added

- Generated sounds: `GeneratedSound`, a sound made as it plays, each voice of it with an `ISoundGenerator` of its own
  that fills its blocks on the output's thread. Its voices are placed in space, panned and turned up or down as any
  other; a generator that ends its sound ends its voice, one that throws is said in `AudioEngine.ProcessorProblem`, and
  each is disposed once its voice is done. An audio source plays one as any sound.
