### Added

- `ComponentSettings`: some of a component's settings as an object of their own - with parts like it and lists of them
  (`ComponentSettingsList`) - so an inspector shows and edits them by path. A change in them counts as the component's,
  copying an entity copies them (`Copy`; `CopyFrom` takes on another's values in place), and a scene keeps them whole as
  an element of the component's entry. Putting a scene's state back gives the settings their values, the same objects.

### Fixed

- Commands recorded once and executed again no longer take in a vertex buffer bound before them: such a buffer could be
  destroyed while the recording still named it, and the graphics driver read what was gone.
