### Added

- Shadows: a light with `Light.IsWithShadows` on casts them in the usual frame, by rays sent ahead of the lit passes,
  on a card that traces rays (`IMainGraphicsDevice.IsRayTracingEnabled`; Metal for now). They fall from what is out of
  the view too, have the holes of masked materials, are as thick as what is seen through, and bend with skinned
  meshes. Terrain and water have none yet, neither theirs nor on them.
- `ForwardPlusRenderingProcessor.CastsShadows`, on at first: whether the usual frame of a view has those shadows at all.
- `Light.SourceRadius`, in meters, and `Light.SourceAngle`, in radians: the size of what gives a lamp's light and a
  directional one's, which its shadows are soft by; 0 for sharp ones. They are kept in scene files, the angle in
  degrees, and `ViewDisplay.RayTraced` takes them too.
- `ViewDisplay.RayTraced` goes by `Light.IsWithShadows` as well: a light with it off shines through everything there
  too. It is off for a light made in code and in scenes saved earlier: such lights cast no shadows there any more.
