### Added

- A scene's own ambient light, background and gravity, saved in its file with the rest of `SceneEnvironment`:
  `AmbientColor` and `AmbientIntensity` - the light every surface gets, a skybox lighting the physically based ones
  instead - `BackgroundColor`, what it is drawn over where no surface is, and `HasOwnGravity` with `Gravity`, which a
  game in the scene pulls by instead of the project's. A new scene has the ambient light and background the drawer had
  before, and the project's gravity.
- `ComponentSettings`: some of a component's settings as an object of their own - with parts like it and lists of them
  (`ComponentSettingsList`) - so an inspector shows and edits them by path. A change in them counts as the component's,
  copying an entity copies them (`Copy`; `CopyFrom` takes on another's values in place), and a scene keeps them whole as
  an element of the component's entry. Putting a scene's state back gives the settings their values, the same objects.

### Fixed

- Commands recorded once and executed again no longer take in a vertex buffer bound before them: such a buffer could be
  destroyed while the recording still named it, and the graphics driver read what was gone.

### Removed

- `ForwardPlusRenderingProcessor.ClearColor` and `ForwardPlusRenderingProcessor.Ambient`: the drawer takes the background
  and the ambient light from the scene it draws (`SceneEnvironment.BackgroundColor`, `AmbientColor`,
  `AmbientIntensity`).
