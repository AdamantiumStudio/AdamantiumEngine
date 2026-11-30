### Changed

- The PBR lighting model has an effect of its own, `PBREffect`, and its shading one include, `PBRLighting.fxh`; the
  sky is `SkyEffect` (the background and the pictures the PBR surfaces take their light from), the glow and the tone
  curve `ToneMapEffect`. `ForwardPlusEffect` keeps the clusters, the simple model, the shadow's depth passes and the
  see-through layers' composite. What every lit effect shares is in `MeshPixel.fxh`, `ClusteredLights.fxh`,
  `Shadows.fxh` and `ColorSpaces.fxh`; `ForwardPlusShading.fxh` is gone.
- A light's fade towards its range and its cone is worked out in one place for both lighting models: a model says what
  one light gives its surface, and the clusters sum that over every light.
- The shadow's cascades are one array, `ShadowCascades`.
- A scene drawn in high dynamic range goes into an `HdrRenderTarget` - a render target of half floats that makes its
  glow and lays itself onto another target through the tone curve. Drawing a picture over a whole target and readying a
  target to be drawn or read are the device's (`IGraphicsDevice.DrawOverTarget`, `DrawPicture`, `PrepareToDraw`,
  `PrepareToRead`, `PrepareToAddTo`, `KeepDepthForNextPass`).
- The sky lights PBR surfaces from two cubes - its light round each normal, and its reflection with a rougher one at
  each smaller level - read with seamless cube filtering, instead of whole-sky pictures clamped short of the poles.
  `IGraphicsDevice.CreateCubeTarget` makes such a cube, and `ITexture.GetPartTarget` draws into one face at one level.
- A scene has one sky for all its views: the first view to need its cubes makes them, and the others' frames wait on a
  timeline semaphore for them (`IGraphicsDevice.CreateTimelineSemaphore`, `TimelineValueOf`). `Satellites.GetOrAdd`
  puts in a satellite the first of its users brings.
- The sky, the editor's grid and the scene go into a linear frame and through one tone curve when the frame has a high
  dynamic range. What draws under the scene tells a linear frame by the format of the target it draws into
  (`SurfaceFormat.TakesLinearLight`), its lines as its cells. `Color.ToLinear` decodes a color from sRGB.
- A material's colour and emission maps are read through `_SRGB` formats, decoded before filtering and mip-mapping, and
  its data maps as they are (`TextureLoadOptions.Srgb`).
- Mesh tangents are weighted by the angle at each corner, as MikkTSpace weights them, and the PBR normal map is turned
  by the vertex tangent; a mesh without tangents still has its frame found in the pixel.

### Fixed

- A PBR surface without a sky took its ambient light by a formula of its own, not the one it takes the sky's by: the
  same white sphere came out differently under an even sky and under the same ambient light.
- A simple surface in a high dynamic range frame was lit in sRGB and then cut off at 1: it is lit in linear light, as a
  PBR one, and gives a glow when it is bright.
- A normal map on a mesh without tangents bent the normal down where its green leans up, and its red the wrong way too:
  it bends as glTF draws it, with tangents and without, on a mirrored copy and on the back of a two-sided surface.
- A picture loaded as colors and the same one loaded as data are kept as two textures (`AssetLoadOptions.Variant`).
- A picture of colors of 16 bits a channel is decoded into linear light as it is loaded, as no sRGB format holds it.

### Removed

- The effects compiler no longer lets two names share a binding of the shared texture table: the tone curve reads the
  multisampled frame through a binding of its own.
