### Added

- `IGraphicsDevice.BeginRendering(in RenderingDescription)` and `EndRendering()` draw from a description in the middle
  of the frame, the way `vkCmdBeginRendering` takes `VkRenderingInfo`: the description names the color targets - or
  one mip level of a texture, every layer of it - how each begins (`LoadAction.Load`, `Clear` or `DontCare`), the
  clear color, the depth buffer, how it begins, its clear depth and stencil, and the target origin - the region of the
  surface the target holds. The caller sets the new rendering's viewports and scissors after beginning it. The device
  makes the barriers, sets the rendering open before aside and, as the rendering ends, leaves its targets to be read
  by shaders and goes on with the rendering set aside as it was: its targets, depth, samples, target origin, viewports
  and scissors. Renderings nest. `RenderingDescription` is a `ref struct` made on the stack for each call.
- `IGraphicsDevice.CopyRegion` copies a region of the target being drawn, scaled over a region of a texture's first
  level, nearest or linear; `BlitImage` copies a whole target over the image shown; `FillMipmaps` makes every level of
  a texture from the one above. Each leaves the open rendering itself, and none takes a command buffer.
- A rendering left for a copy opens again only when the next draw needs it, so copies one after another make no empty
  renderings between them; it opens before a pass's resources are pushed, and after a barrier that lets it read the
  depth the copies left.
- `TransitionToShaderRead` takes `everySample`, to leave a target's own samples to be read too, not only what it
  resolves into.

### Changed

- Beginning a rendering, recording an image barrier and recording a blit allocate nothing: their Vulkan descriptions
  are made once and filled anew each time (barriers under a lock, as any thread may record one). Renderings begun from
  descriptions, copies and filled levels allocate nothing once the frames have warmed up; a test measures it.
- `BeginDraw`'s `beforeRenderPass` is an `Action`, not an `Action<CommandBuffer>`: what runs before the pass records
  through the device.
- `IGraphicsDevice.BeginRendering(bool, ...)` takes no command buffer: it opens the pass on the device's current one.
- The engine's drawing into textures goes through these operations: the skybox's light and reflection cubes, a scene's
  glow, a universe's output copied to what shows it and an environment capture's levels.
- The device knows whether a rendering is open, and as a frame broken off inside renderings begun from descriptions is
  followed by the next, it gives back what was drawn into before the first of them.
- `ResumeRendering` makes the depth the suspended pass wrote visible to the reopened one itself: the engine no longer
  calls `PreserveDepthBetweenPasses` before it.

### Fixed

- `FillMipmaps` of a texture with one level recorded a blit of no levels; now it does nothing.

### Removed

- `IGraphicsDevice.BeginRendering(ITexture, uint)`: a description with a texture and a level takes its place.
- The `BlitImage(CommandBuffer, ITexture, ITexture)` extension of `IGraphicsDevice` and `Texture.FillMipmaps(CommandBuffer)`:
  the device's own `BlitImage` and `FillMipmaps` take their place.
- `IGraphicsDevice.ShadersBoundFor` and `ShadersBound`: the Vulkan device binds a pass's shaders only when other shaders
  are bound.
