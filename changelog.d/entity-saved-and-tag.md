### Added

- `Entity.IsTransient`: an entity made again whenever it is needed - a piece of terrain, from its seed. A scene saved
  leaves it out, with what stands under it, and `SceneCapture.Keeps` says it keeps neither; a copy is transient too.
  `Entity.Tag`, whatever its maker keeps with an entity, is described.
