### Changed

- The PBR lighting model has an effect of its own, `PBREffect`, and its shading one include, `PBRLighting.fxh`; the
  skybox is `SkyboxEffect` (the background and the environment map the PBR surfaces take their light from), the glow and the tone
  curve `ToneMapEffect`. `ForwardPlusEffect` keeps the clusters, the simple model and the see-through layers' composite.
  What every lit effect shares is in `MeshPixel.fxh`, `ClusteredLights.fxh` and `ColorSpaces.fxh`;
  `ForwardPlusShading.fxh` is gone.
- A light's fade towards its range and its cone is worked out in one place for both lighting models: a model says what
  one light gives its surface, and the clusters sum that over every light.
- A scene drawn in high dynamic range goes into an `HdrRenderTarget` - a render target of half floats that makes its
  glow and lays itself onto another target through the tone curve. Screen passes - a shader over a whole target by one
  triangle - and the layout transitions between drawing and reading a target are the device's
  (`IGraphicsDevice.DrawScreenTriangle`, `DrawScreenPass`, `TransitionToRenderTarget`, `TransitionToShaderRead`,
  `TransitionToBlend`, `PreserveDepthBetweenPasses`).
- The skybox is a cube texture - it is loaded from its asset by `SceneBuilder.LoadSkyboxAsync` - a scene's beside
  its models, and only when the scene names one; `Build` takes it. It lights PBR surfaces through an environment map of two
  cubes - the light round each normal, and what is mirrored with a rougher surface at each smaller level - read with
  seamless cube filtering, instead of whole-sky pictures clamped short of the poles. Without a skybox they read a white
  cube in the ambient light's color (`EnvironmentIntensity`), so one formula lights both. The map is made again when the
  skybox changes, and a skybox that is not a cube is drawn as none, told once in the log.
- `IGraphicsDevice.DrawScreenPass(pass, texture, level)` draws into every layer of one level at once - an instance a
  layer, the vertex shader sending each into its own (`shaderOutputLayer`, now a required device feature): every face of
  a cube in one draw, with no geometry shader. `TextureCube.New` makes a cube to draw into, `TextureCube.OfColor` one of
  a single color, and `ITexture.GetLevelView` is the view of a level - for a cube, an array of its six faces.
- A scene has one environment map for all its views: the first view to need it makes it, and the others' frames wait on
  a timeline semaphore for it (`IGraphicsDevice.CreateTimelineSemaphore`, `TimelineValueOf`). `Satellites.GetOrAdd`
  puts in a satellite the first of its users brings.
- A device lost takes the skybox with it, and it is loaded again with the materials' textures, as colors.
- The skybox, the editor's grid and the scene go into a linear frame and through one tone curve when the frame has a high
  dynamic range. What draws under the scene tells a linear frame by the format of the target it draws into
  (`SurfaceFormat.TakesLinearLight`), its lines as its cells. `Color.ToLinear` decodes a color from sRGB.
- A material's colour and emission maps are read through `_SRGB` formats, decoded before filtering and mip-mapping, and
  its data maps as they are (`TextureLoadOptions.ColorSpace`, `TextureColorSpace.Srgb` or `Linear`). A material's
  textures are reached by slot as well as by property: `Material.GetTexture`, `SetTexture` and `GetTexturePath` take a
  `MaterialTexture`, whose `HoldsColors()` tells colors from data.
- Mesh tangents are weighted by the angle at each corner, as MikkTSpace weights them, and the PBR normal map is turned
  by the vertex tangent; a mesh without tangents still has its frame found in the pixel.

### Fixed

- A PBR surface without a skybox took its ambient light by a formula of its own, not the one it takes the skybox's by:
  the same white sphere came out differently under an even skybox and under the same ambient light.
- A simple surface in a high dynamic range frame was lit in sRGB and then cut off at 1: it is lit in linear light, as a
  PBR one, and gives a glow when it is bright.
- A normal map on a mesh without tangents bent the normal down where its green leans up, and its red the wrong way too:
  it bends as glTF draws it, with tangents and without, on a mirrored copy and on the back of a two-sided surface.
- A picture loaded as colors and the same one loaded as data are kept as two textures (`AssetLoadOptions.Variant`).
- A picture of colors of 16 bits a channel is decoded into linear light as it is loaded, as no sRGB format holds it.

### Removed

- Shadow maps: the directional light's cascaded shadow, its depth passes, `ForwardPlusRenderingProcessor.ShadowDistance`
  and `IGraphicsDevice.CreateReadableDepthBuffer`, with `Light.ShadowMapResolution`, its `ShadowMapResolution` in the
  scene file (an older file that has it still reads) and the unused `Light.DepthBias`. Shadows are to come back traced
  by rays; a light's `IsWithShadows` stays for them.
- `ForwardPlusWireEffect` and `ForwardPlusRenderingProcessor.WireWidth`: a mesh's wireframe is drawn by the line pass
  on every GPU, over a shaded mesh too, and the device no longer asks for `VK_KHR_fragment_shader_barycentric`
  (`MainGraphicsDevice.FragmentBarycentricSupported` is gone).
- The effects compiler no longer lets two names share a binding of the shared texture table: the tone curve reads the
  multisampled frame through a binding of its own.
