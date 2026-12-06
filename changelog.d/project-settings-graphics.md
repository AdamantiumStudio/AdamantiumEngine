### Added

- `ProjectSettings` (`.asettings`): a game project's settings, a section for each part of the game - `Physics`
  (`ProjectPhysics`) and `Graphics` (`ProjectGraphics`). A project's `.aphysics` file of before is read as the settings
  with that physics (`ReadFromPhysicsAlone`), so a tool can write it again as `.asettings`.
- `ProjectGraphics`: `LensDropsAfterSurfacing` and `LensDropsInRain` - whether water drops show on the camera's lens as
  it comes up out of water and in rain. `ProjectGraphics.Of(world)` is the world's own, the game's settings copied in as
  it starts.
- Water on the camera's lens: `Camera.WetLens()` wets it as it comes up out of water, and `ForwardPlusRenderingProcessor`
  draws over the frame a sheet of water that runs off the lens and breaks into drops, which bend what is behind them,
  run down and dry in `LensDropsDrySeconds`. Each wetting is laid out its own way. Nothing is drawn or copied while the
  lens is dry.

### Changed

- `UniverseLaunch.ProjectPhysicsPath` is `ProjectSettingsPath`: the game reads the project's settings, physics and
  graphics, from it.
- `IGraphicsDevice.CopyIntoLayer` copies from any texture, not only a render target.
