### Added

- Shaders trace rays through a scene, on Metal so far: `RayTracingGeometry` holds the triangles of a mesh as rays find
  them, `RayTracingScene` its copies where each frame puts them, each a `RayTracingInstance`. An effect declares a
  `RaytracingAccelerationStructure` and is given the scene like any other parameter; `RayQuery` traces it from pixel and
  compute shaders alike.
- `Rays.fxh` finds what a ray meets among the copies of a scene, with its normal, tangent and texture coordinates, and
  tells whether anything is in its way. A clear texel of a copy that is not `IsOpaque` lets the ray through.
- `GraphicsAdapter.SupportsRayTracing` and `IMainGraphicsDevice.IsRayTracingEnabled` tell whether the graphics card
  traces rays. Vulkan and WebGPU refuse with the reason.
- `ViewDisplay.RayTraced` draws a view's scene by rays: reflections, shadows and light thrown from one surface to
  another, by the lighting models and materials of the usual frame. Each frame adds a path a pixel to the picture, which
  clears while nothing in it changes; `ForwardPlusRenderingProcessor.RayTracedFrames` tells how many it is made of.
  Models bent by a skeleton are reflected and throw shadows in the pose they stand in. Terrain, water and particles are
  drawn over it as before: they are not reflected, nor seen through glass that stands before them. Where the graphics
  card traces no rays the view is drawn as usual.
- A view drawn by rays is clear in motion as well, on a Mac with macOS 26 and later: while the camera, a model or its
  skeleton moves, a denoiser clears a ray for every four pixels by the frames before. What polished surfaces mirror
  stays sharp as well. At rest the picture goes on to the exact one, without a jump.
- `Denoiser` clears the noise of the few rays a frame traces, told of the depth, the motion, the normals and the colors
  of what they met (`DenoiserInputs`), and makes a picture larger than their number (`DenoiserDescription`). It is made
  aside: `IsReady` tells when. `GraphicsAdapter.SupportsDenoising` tells whether the graphics card has one.
- `RayTracingGeometry.NewMovable` makes triangles whose corners move after: `Move` takes them where a buffer has them
  now, within a frame and several times cheaper than making them anew.

### Fixed

- An orthographic view no longer shows a false bright rim round lit surfaces, nor their highlights out of place: light
  is reflected toward the direction the view looks from, and not toward a point.
- Normals of a model scaled more along one axis than another, by its place or by a joint, are perpendicular to its
  surface. They used to tilt with the stretch, which skewed the light on it.
