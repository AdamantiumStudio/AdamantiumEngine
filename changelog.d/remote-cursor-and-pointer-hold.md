### Added

- Adamantium.Multiverse.Remote: `IUniverseViewer.ShowCursor` and `IUniverseViewer.HoldPointer` - the host tells its viewer
  the cursor the universe asks for over its frames, and when it holds the pointer for a drag or lets go of it.
- Adamantium.Multiverse: `InputWormhole.Cursor`, the cursor shown over the output, so a game's code sets it where it
  holds the pointer.

### Fixed

- Adamantium.UniverseHost: a universe shown in another process kept its cursor and its hold of the pointer to itself -
  `RemoteUniverseOutput` stored the cursor and ignored `HoldPointer`; both are now told to the viewer.
