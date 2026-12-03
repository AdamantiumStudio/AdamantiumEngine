### Added

- `EnvironmentCapture`: the scene around its entity captured into a cube, which PBR surfaces inside its box take their
  light and reflections from instead of the skybox's. It has the box's `Size`, a `BlendDistance` it gives way over,
  the cube's `Resolution` and the `Range` it captures to; farther off, the skybox shows. It is captured when it comes
  into a scene, again when its entity moves or its range or resolution change, and when `Capture()` asks - not every
  frame. Reflections are read where they meet the box (box projection). Of overlapping captures the smaller boxes come
  first; a view is lit by at most `ForwardPlusRenderingProcessor.MaxCaptures` (8) of them. A capture sees the scene
  with its direct lights and the skybox, not other captures, see-through surfaces or what an editor draws. An editor
  that shows the selected colliders (`ShowsSelectedColliders`) shows a selected capture's box too, in `CaptureColor`.
- `IGraphicsDevice.CopyIntoLayer`, copying a target drawn into a layer of a cube; `Texture.FillMipmaps(CommandBuffer)`,
  making a texture's levels, every layer, in the frame's own commands; `TimelineSemaphore` in `Adamantium.Graphics.Core`.

### Changed

- `ForwardPlusRenderingProcessor` prepares and draws a view for the camera and area it is given; a window's view is
  drawn as before.
- The environment map's timeline is the general `TimelineSemaphore`.
