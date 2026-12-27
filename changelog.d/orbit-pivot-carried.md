### Fixed

- Alt with the right button turned a camera about a point left behind when the camera was carried along with a thing
  that moves (`Camera.Carry`) - a planet in its orbit, with the scene's time running: the point was taken once, in
  the world. The camera remembers it now (`Camera.OrbitPivot`), and it goes along as the camera is carried.
