### Fixed

- Smoothing by the frames before (`AntiAliasing.Temporal`) did nothing in a scene not of high dynamic range: the
  scene is now drawn apart, in the output's own format, whenever its smoothing is not by samples, and laid over the
  frame as it is where there is no tone curve. `AntiAliasing.Off` there now gives one sample a pixel as well.
