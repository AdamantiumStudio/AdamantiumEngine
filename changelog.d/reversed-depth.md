### Changed

- Depth is reversed, always: a camera's projections put the near plane at clip depth 1 and the far plane at 0, the
  device's default depth test passes the greater (`GreaterOrEqual`) and a pass clears depth to 0. With the float depth
  buffer the precision is then about even out to the far plane, where it was almost none: lines lying on far ground -
  a collider's outline - no longer flicker in and out of it, nor do the far sides of distant ridges show through. The
  camera keeps its far plane. Its frustum, picking ray, the scene grid, lines drawn toward the eye, wires over shaded
  surfaces and a sprite batch's layers all follow.
- `IGraphicsDevice.ClearDepthInRect` takes the depth to clear to, by default 0 - the farthest.

### Removed

- `CameraBase.IsDepthInversed` and the cameras' `inverseDepth` constructor parameters: nothing read them, and depth is
  now reversed always.
