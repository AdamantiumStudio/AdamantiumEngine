### Added

- `UniverseOutput.ShownSize`: the size an output's frame is shown at, larger than the one it is drawn at when its host
  draws it smaller to draw faster; and `UniverseOutput.ShownFrameDrawer`, what draws over the frame at that size
  (`IShownFrameDrawer`), through a `ShownFrame` it is stretched into. A game debugged in a process of its own is told
  both sizes (`IUniverseHostService.Resize`).
