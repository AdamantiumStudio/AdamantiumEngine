### Added

- Shadows: a light with `Light.IsWithShadows` on casts them in the usual frame, by rays sent ahead of the lit passes,
  on a card that traces rays (`IMainGraphicsDevice.IsRayTracingEnabled`; Metal for now). They fall from what is out of
  the view too, have the holes of masked materials, are as thick as what is seen through, and bend with skinned
  meshes. Terrain and water have none yet, neither theirs nor on them.
- `ForwardPlusRenderingProcessor.CastsShadows`, on at first: whether the usual frame of a view has those shadows at all.
- `Light.SourceRadius`, in meters, and `Light.SourceAngle`, in radians: the size of what gives a lamp's light and a
  directional one's, which its shadows are soft by; 0 for sharp ones. They are saved in scene files, the angle in
  degrees, and `ViewDisplay.RayTraced` takes them too.
- `ViewDisplay.RayTraced` goes by `Light.IsWithShadows` as well: a light with it off shines through everything there
  too. It is off for a light made in code and in scenes saved earlier: such lights cast no shadows there any more.
- Reflections: with `SceneEnvironment.HasTracedReflections` on, off at first and saved in scene files, physically based
  surfaces of the usual frame mirror what is round them - out of the view too, with its shadows - found by rays, and the
  environment map where these meet nothing. What they mirror is blurred as far as they are rough, and the more the
  farther off it is; nothing of earlier frames is taken for that, so nothing trails behind what moves. From a roughness
  of 0.6 on, and of 0.2 on for see-through ones, which are not blurred, a surface mirrors the map alone, and a mirror
  seen in a mirror does too. Terrain and water are not mirrored.
  A blurred mirror sends one ray for every four pixels: a lamp smaller than what lies between them may flicker as it
  moves, and in a flat view a bumpy surface lacks the faint glow far from what it mirrors.
- `ForwardPlusRenderingProcessor.ReflectionLevel`, of the new enum `ReflectionLevel`: which of those reflections a view
  has - `Off`, `Sharp`, with rough surfaces mirroring the map alone, or `SharpAndBlurred`, as at first.

### Changed

- Metal: the pipeline of a compute pass is made at its first dispatch, as those that draw are at their first draw, and
  not with the effect. An effect with a long compute shader it does not use yet is ready sooner.
- Vulkan: shaders may compute with 16-bit numbers where the graphics card has `shaderFloat16` and `shaderInt16`. A pass
  that needs them refuses to be applied on a card without them, saying so.
