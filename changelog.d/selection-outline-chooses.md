### Added

- `SelectionOutline.IsOutlined`: whether an entity's own meshes are outlined when it, or what it is under, is selected
  or under the pointer; a processor derived from it leaves out what its application does not outline.
- `ToolsOverlayProcessor.AddToOutline` and `DrawAddedOutline`: an outline put together one entity at a time, then drawn
  round the joint silhouette.
