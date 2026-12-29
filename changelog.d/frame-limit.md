### Added

- `IUniverse.FrameLimit`: the most frames a universe on a loop of its own runs a second, set from any thread; 0, the
  default, for as many as its outputs show.

### Changed

- A game plays in an `IGameUniverse`, which `GameUniverse` is: `GamePlayer` and the universe host take the interface, not
  the class. `IUniverse` gives its `Assets` and `GraphicsDeviceService`, and makes and removes its outputs
  (`CreateOutputFromContext`, `RemoveWindowByContext`).
