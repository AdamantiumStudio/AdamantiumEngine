### Changed

- `ForwardPlusRenderingProcessor` draws the opaque meshes' depth before it shades them, so each pixel is shaded once, by
  the surface seen there: a mesh's back, its inside and what it hides of itself no longer cost their shading. A truck of
  186 two-sided parts filling a 3724 by 1698 view with four samples takes about 8 ms of the card instead of 11.6. Meshes
  whose texture cuts holes in them are shaded as before. `DrawCalls` counts these draws too.
- Slang 2026.24.2, in `Adamantium.Vulkan.Slang` 1.3.0. A project that names that package itself names 1.3.0 too.
- The band of a selection's outline does not look round the pixels inside what is selected.

### Fixed

- The effects that draw a scene's meshes mark their position `[vk::invariant]`, so passes that place a mesh alike agree
  on its depth to the last bit. On Metal, shader libraries are compiled to keep it.
