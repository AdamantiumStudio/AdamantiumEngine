### Added

- An application's own universe host: `GameUniverse` is public and can be derived from - a derived universe adds what
  it gives a game in `Initialize`, after the base's - and `UniverseHost(makeUniverse)` and
  `Program.Run(args, makeUniverse)` play the game in what the application makes. `Adamantium.UniverseHost` plays as
  before.
