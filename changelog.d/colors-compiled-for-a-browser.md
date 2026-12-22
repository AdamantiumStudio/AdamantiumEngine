### Fixed

- An application compiled ahead of time for a browser failed at its first color read from markup, with "function signature
  mismatch". `Color` and `ColorBGRA` no longer state the size they have anyway, which Mono's compiler calls wrongly.
