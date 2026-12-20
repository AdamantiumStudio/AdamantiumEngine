### Added

- `IGraphicsDevice.BeginRenderingInto` and `EndRenderingInto` draw into a texture in the middle of the frame: into a
  render target and an optional depth buffer, cleared to a color or drawn over what it holds, either the whole of it
  from its corner or, given an origin, the region of the surface it holds, viewports and scissors kept; or into every
  layer of one mip level of a texture. The device suspends the pass that was open, makes the barriers, sets the targets,
  the samples, the origin and the clip, and as the drawing ends leaves the texture to be read by shaders, gives back
  the targets, depth, clear color, samples, origin, viewports and scissors, and goes back to what was drawn into
  before - the frame's targets or the level of a texture. Drawings into textures nest.
- `IGraphicsDevice.CopyRegion` copies a region of the target being drawn, scaled over a region of a texture's first
  level, nearest or linear; `BlitImage` copies a whole target over the image shown; `FillMipmaps` makes every level of
  a texture from the one above. Each leaves the open pass itself, and none takes a command buffer.
- A pass left for a copy or a drawing into a texture opens again only when the next draw needs it, so copies and
  drawings one after another make no empty passes between them; it opens before a pass's resources are pushed, and
  after a barrier that lets it read the depth the copies left.
- `TransitionToShaderRead` takes `everySample`, to leave a target's own samples to be read too, not only what it
  resolves into.

### Changed

- `BeginDraw`'s `beforeRenderPass` is an `Action`, not an `Action<CommandBuffer>`: what runs before the pass records
  through the device.
- `IGraphicsDevice.BeginRendering` takes no command buffer: it opens the pass on the device's current one.
- The engine's drawing into textures goes through these operations: the skybox's light and reflection cubes, a scene's
  glow, a universe's output copied to what shows it and an environment capture's levels.
- The device knows whether a pass is open, and as a frame broken off inside drawings into textures is followed by the
  next, it gives back what was drawn into before the first of them.
- `ResumeRendering` makes the depth the suspended pass wrote visible to the reopened one itself: the engine no longer
  calls `PreserveDepthBetweenPasses` before it.

### Fixed

- `FillMipmaps` of a texture with one level recorded a blit of no levels; now it does nothing.

### Removed

- `IGraphicsDevice.BeginRendering(ITexture, uint)`: `BeginRenderingInto` with a level takes its place.
- The `BlitImage(CommandBuffer, ITexture, ITexture)` extension of `IGraphicsDevice` and `Texture.FillMipmaps(CommandBuffer)`:
  the device's own `BlitImage` and `FillMipmaps` take their place.
- `IGraphicsDevice.ShadersBoundFor` and `ShadersBound`: the Vulkan device binds a pass's shaders only when other shaders
  are bound.
