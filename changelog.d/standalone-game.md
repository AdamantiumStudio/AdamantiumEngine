### Added

- `GamePlayer` plays a game in a `GameUniverse` - its content, code, scene, camera and services - the same way in the
  process the editor debugs and in an application of its own; what it plays is said by a `GameLaunch`.
- `GameUniverse` takes the graphics devices of the application that shows it, and tells its own cameras from the game's
  (`IsOwnCamera`).

### Changed

- `UniverseHost` starts its game through `GamePlayer`.
