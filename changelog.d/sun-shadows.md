### Added

- The brightest directional light that casts shadows casts them on a device with no ray tracing too: what stands in its
  way is drawn from it into four squares round the eye, each wider and coarser than the one before, up to 900 meters
  off. A light whose shadows are found by rays has them as before.
- `ForwardPlusRenderingProcessor` lets a derived processor have its own drawing cast into them (`ShadowsOf`,
  `PrepareShadowCasters`, `DrawShadowCasters`, a `ShadowView` each) and read them (`GiveShadow`);
  `Includes/ShadowCaster.fxh` is what its shaders write there.
