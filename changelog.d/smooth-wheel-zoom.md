### Changed

- The wheel zooms a camera smoothly: each turn of it sets the camera gliding, over `CameraBase.ZoomTime` milliseconds,
  rather than jump. 0 zooms at once, as before.
