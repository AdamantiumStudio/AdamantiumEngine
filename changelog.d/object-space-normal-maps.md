### Added

- `Material.IsNormalMapInObjectSpace`: the normal map holds the mesh's own normals rather than bends of its tangent
  frame - a generated ground's, worked out from its heights, which lights it per pixel however coarse its mesh.
- A collider's hidden lines are drawn too, dimmed, under what hides them.
- `UniverseCameras.CollectCurrentCameras(universe, cameras, scene)`: the cameras of the visible outputs showing one
  scene.

### Fixed

- A smooth surface seen at a slant went black in wedges: the normal was turned over whenever it leaned away from the
  eye, though the front of the triangle was seen, and was then lit from below. It is turned over only when the back of
  the triangle is seen.
- A collider's lines no longer flicker in and out of the surface they lie on: they are drawn a little toward the eye.
