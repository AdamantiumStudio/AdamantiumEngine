### Changed

- `Camera.Zenith` is null where nothing says which way is up, instead of the world's up. With planets or stars about,
  such a camera goes on by the vertical it turned about - a planet's, or one given it by `Camera.KeepVertical` - until
  something else turns it; with none, by the world's, as before. `Camera.Level` stands it by the world's up.
- `Camera.SetFreeCamera` with a place to look at drops the zenith and the ground the camera was held by before.
- In the trackball orbit style the plain look - the right button without Alt, the arrow keys - turns freely too, over
  the top: `UniverseOutput.OrbitStyle` was heard by the orbit alone. `Camera.Look` turns a free camera in either style.

### Fixed

- A camera gone from a planet's side or bottom into space turned askew - sideways for up, or left for right: its
  vertical jumped from the planet's to the world's. It turns now as it did on the planet. One turned in space by the
  orientation gizmo or a saved view turns toward its own right as well.
