### Changed

- Names say what a thing is, not that it was "chosen" or "kept". An import setting of a list has `Values` of
  `ImportSettingValue` and the kind `ImportSettingKind.List`; `SceneSnapshot.KeepChanges` gives `RecordedChanges`; what a
  click selects is told by `Selection.GetClickTarget`, what a click with Control takes out of the selection by
  `GetDeselectTarget`, and what either means at a ray by `ToolsService.GetClickTarget`; `ControlsPlace.IsKept` is
  `IsSaved`.

### Fixed

- A plate moved in the editor on a part of a model stays where it was put: a part with nothing else edited was left out
  of the model's file as `ContentBuilder.WriteEdits` wrote it.
