### Changed

- The PBR lighting model has an effect of its own, `PBREffect`, and its shading one include, `PBRLighting.fxh`; the
  sky is `SkyEffect` (the background and the pictures the PBR surfaces take their light from), the glow and the tone
  curve `ToneMapEffect`. `ForwardPlusEffect` keeps the clusters, the simple model, the shadow's depth passes and the
  see-through layers' composite. What every lit effect shares is in `MeshPixel.fxh`, `ClusteredLights.fxh`,
  `Shadows.fxh` and `ColorSpaces.fxh`; `ForwardPlusShading.fxh` is gone.
- A light's fade towards its range and its cone is worked out in one place for both lighting models: a model says what
  one light gives its surface, and the clusters sum that over every light.
- The shadow's cascades are one array, `ShadowCascades`.

### Fixed

- A PBR surface without a sky took its ambient light by a formula of its own, not the one it takes the sky's by: the
  same white sphere came out differently under an even sky and under the same ambient light.
- A simple surface in a high dynamic range frame was lit in sRGB and then cut off at 1: it is lit in linear light, as a
  PBR one, and gives a glow when it is bright.

### Removed

- The effects compiler no longer lets two names share a binding of the shared texture table: the tone curve reads the
  multisampled frame through a binding of its own.
