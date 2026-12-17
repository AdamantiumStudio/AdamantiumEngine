### Added

- `ComponentSettings`: some of a component's settings as an object of their own - with parts like it and lists of them
  (`ComponentSettingsList`) - so an inspector shows and edits them by path. A change in them counts as the component's,
  copying an entity copies them (`Copy`; `CopyFrom` takes on another's values in place), and a scene keeps them whole as
  an element of the component's entry. Putting a scene's state back leaves settings that did not change the same objects.
