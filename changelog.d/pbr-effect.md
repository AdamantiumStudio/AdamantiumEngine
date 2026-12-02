### Changed

- The PBR shading is one include, `PBRLighting.fxh`, and `ForwardPlusEffect` draws it as a technique of its own, `PBR`,
  beside the simple model's `ForwardPlus` technique, the clusters and the see-through layers' composite: one effect, its
  parameters set once by their properties. Another rendering technique takes the same include with its own light loop.
  The skybox is `SkyboxEffect` (the background and the environment map the PBR surfaces take their light from), the glow
  and the tone curve `ToneMapEffect`. What the lit techniques share is in `MeshPixel.fxh`, `ClusteredLights.fxh` and
  `ColorSpaces.fxh`; `ForwardPlusShading.fxh` is gone. `MeshDrawGroup.Effect` is gone: every group is the one effect's.
- A light's fade towards its range and its cone is worked out in one place for both lighting models: a model says what
  one light gives its surface, and the clusters sum that over every light.
- A scene drawn in high dynamic range goes into an `HdrRenderTarget` - a render target of half floats with the copies
  its glow is made in (`GlowCopies`); the scene's processor draws the glow and the tone curve. The layout transitions
  between drawing and reading a target are the device's (`IGraphicsDevice.TransitionToRenderTarget`,
  `TransitionToShaderRead`, `TransitionToBlend`, `PreserveDepthBetweenPasses`). A processor draws a pass over its whole
  target with `RenderingProcessor.DrawOverTarget`, and into a target beside the frame with `DrawInto`; it leaves the frame
  for targets beside it, keeping its depth, with `LeaveFrameFor` and comes back with `ReturnToFrame`.
- The skybox is a cube texture - it is loaded from its asset by `SceneBuilder.LoadSkyboxAsync` - a scene's beside
  its models, and only when the scene names one; `Build` takes it. It lights PBR surfaces through an environment map of two
  cubes - the light round each normal, and what is mirrored with a rougher surface at each smaller level - read with
  seamless cube filtering, instead of whole-sky pictures clamped short of the poles. Without a skybox they read a white
  cube in the ambient light's color (`EnvironmentIntensity`), so one formula lights both. The map is made again when the
  skybox changes, and a skybox that is not a cube is drawn as none, told once in the log.
- `IGraphicsDevice.BeginRendering(texture, level)` opens rendering into every layer of one level at once - a draw's
  instance a layer, the vertex shader sending each into its own (`shaderOutputLayer`, now a required device feature):
  every face of a cube in one draw, with no geometry shader. The `SceneBackgroundProcessor` draws the skybox and the
  environment map this way. `TextureCube.New` makes a cube to draw into, `TextureCube.OfColor` one of
  a single color, and `ITexture.GetLevelView` is the view of a level - for a cube, an array of its six faces.
- A scene has one environment map for all its views: the first view to need it makes it, and the others' frames wait on
  a timeline semaphore for it (`IGraphicsDevice.CreateTimelineSemaphore`, `TimelineValueOf`). `Satellites.GetOrAdd`
  puts in a satellite the first of its users brings.
- A device lost takes the skybox with it, and it is loaded again with the materials' textures, as colors. A texture
  that no longer loads is left out, told in the log, and the others still load.
- The skybox, the editor's grid and the scene go into one high dynamic range target and through one tone curve when
  the scene has a high dynamic range. Everything drawn - the scene's shaders, its wires and colliders, the grid - takes
  the color space of the target it draws into from that target's format (`SurfaceFormat.SupportsLinearColorSpace`).
  `Color.ToLinear` decodes a color from sRGB.
- A material's colour and emission maps are read through `_SRGB` formats, decoded before filtering and mip-mapping, and
  its data maps as they are (`TextureLoadOptions.ColorSpace`, `TextureColorSpace.Srgb` or `Linear`). A material's
  textures are reached by slot as well as by property: `Material.GetTexture`, `SetTexture` and `GetTexturePath` take a
  `MaterialTexture`, whose `HoldsColors()` tells colors from data and `LoadOptions()` says how the slot's texture is
  loaded. `TextureLoadOptions.Colors` loads a picture of colors kept once, as the skybox is.
- Mesh tangents are weighted by the angle at each corner, as MikkTSpace weights them, and the PBR normal map is turned
  by the vertex tangent; a mesh without tangents still has its frame found in the pixel.

### Fixed

- A PBR surface without a skybox took its ambient light by a formula of its own, not the one it takes the skybox's by:
  the same white sphere came out differently under an even skybox and under the same ambient light.
- A simple surface in a high dynamic range frame was lit in sRGB and then cut off at 1: it is lit in linear light, as a
  PBR one, and gives a glow when it is bright.
- A normal map on a mesh without tangents bent the normal down where its green leans up, and its red the wrong way too:
  it bends as glTF draws it, with tangents and without, on a mirrored copy and on the back of a two-sided surface.
- A picture loaded as colors and the same one loaded as data are kept as two textures (`AssetLoadOptions.Variant`, a
  value compared by its fields: a texture's color space and whether its mip levels are made).
- A picture of colors of 16 bits a channel is decoded into linear light as it is loaded, as no sRGB format holds it.

### Removed

- `Light.ShadowMapResolution`, its `ShadowMapResolution` in the scene file (an older file that has it still reads) and
  the unused `Light.DepthBias`: shadows are to come traced by rays, not from shadow maps; a light's `IsWithShadows`
  stays for them.
- `ForwardPlusWireEffect` and `ForwardPlusRenderingProcessor.WireWidth`: a mesh's wireframe is drawn by the line pass
  on every GPU, over a shaded mesh too, and the device no longer asks for `VK_KHR_fragment_shader_barycentric`
  (`MainGraphicsDevice.FragmentBarycentricSupported` is gone).
- `CameraGizmo.DrawDebugCamera` and `CameraGizmo.SetSelected`: nothing called them, and the debug drawing named a pass
  no effect has.

### Changed (API)

- `SpriteBatch.Begin` takes a `SpriteEffect` of the caller's, not any `Effect`: its parameters and its pass are set by
  their properties, not looked up by name.
