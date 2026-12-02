### Added

- `Skybox`, a component: what lies far off round the scene, drawn behind it and lighting its PBR surfaces. It names
  its cube's asset (`TexturePath`) or is given a cube made in code (`Texture`), and has a `Strength`. It turns as its
  entity does, the light it gives with it. A scene shows one enabled skybox; with several, the log says so. The cube is
  loaded from its asset by what draws it, when the asset is named and again when a lost device takes the cube with it;
  an asset that does not load is told in the log, and the skybox is drawn as none until another device or scene asks
  for it again. An entity with nothing else of its own shows the skybox's icon while it has one. The scene's file keeps it as it keeps the other
  components by type. The editor lists it in the new `ComponentGroups.Environment`, with `EntityIconKeys.Skybox`.
  `SceneEnvironment` keeps how the frame is brought to the screen.
