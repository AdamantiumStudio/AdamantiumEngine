### Added

- `SceneFile.RenameLayer` and `NamesLayer`: every entry's body and collider on a physics layer put on another, or
  looked for.
- `RecordedChanges.RenameLayer` and `NamesLayer`: a layer renamed while a game's changes are held is renamed at both
  moments and in the entities held out of the scene, so the changes put back either way name the new layer.
