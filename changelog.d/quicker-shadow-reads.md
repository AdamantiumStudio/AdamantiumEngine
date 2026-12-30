### Changed

- The shadows of a directional light are read in less time: the loops that read them are laid out in full, which
  `[unroll]` alone does not do on Metal.
