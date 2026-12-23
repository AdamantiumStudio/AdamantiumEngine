### Added

- Shaders trace rays through a scene, on Metal so far: `RayTracingGeometry` holds the triangles of a mesh as rays find
  them, `RayTracingScene` its copies where each frame puts them, each a `RayTracingInstance`. An effect declares a
  `RaytracingAccelerationStructure` and is given the scene like any other parameter; `RayQuery` traces it from pixel and
  compute shaders alike.
- `Rays.fxh` finds what a ray meets among the copies of a scene, with its normal, tangent and texture coordinates, and
  tells whether anything is in its way. A clear texel of a copy that is not `IsOpaque` lets the ray through.
- `GraphicsAdapter.SupportsRayTracing` and `IMainGraphicsDevice.IsRayTracingEnabled` tell whether the graphics card
  traces rays. Vulkan and WebGPU refuse with the reason.

### Fixed

- Normals of a model scaled more along one axis than another, by its place or by a joint, are perpendicular to its
  surface. They used to tilt with the stretch, which skewed the light on it.
