### Added

- `ISceneShading`: an entity service of a world that draws its scenes by a module's own effect, built on the engine's -
  to add techniques for what the module draws, or to change how sunlight reaches every surface. One that cannot be made,
  or lacks a pass of the engine's, is said in the log, and the engine's own draws the scene.
- `Material.Shading` (`MaterialShading`): a surface shaded by a technique of the module's in place of its lighting
  model's shaders, reading what the module uploads for each copy.
- The engine's scene shading is a header, `Includes/ForwardPlus.fxh`, that an effect includes whole: define
  `SUNLIGHT_SHARE(position, toLight)` first to say how much of a directional light gets to a place, and add techniques
  after it. The `Adamantium.FX` package brings the engine's effect headers with it.
- An effect's headers can hold techniques: an effect that includes one has them too.
- A generated effect class gives its compiled effect, `Compiled`, and can be made from another compiled effect built on
  its shaders.
