### Changed

- `Adamantium.UI3D` stands on the UI's base: `UIComponent3D` is a `FundamentalUIComponent` and an `IUIComponent3D` -
  what the processor, containers and copies work with - its controls' properties
  are `AdamantiumProperty`s - styles, bindings, `DataContext` and inherited values as the 2D controls have them. A tree
  of controls stays within one entity: its root is a component of the entity, the rest are its visual and logical
  children; `Border3D` (a background and a padding round one child) and `StackPanel3D` (children one above another or
  side by side, with a spacing) hold several. The controls are named with `3D` - `TextBlock3D`, `ProgressBar3D`,
  `IconPresenter3D`, `Badge3D`, `Border3D`, `StackPanel3D` - so neither a reader nor markup takes one for a 2D control.
  `FontFamily`, `FontSize` and `Foreground` are inherited down the tree; only `TextBlock3D` draws text - `Badge3D` is a
  background round a `TextBlock3D` of its own. A
  control's look is its own properties (`Background`, `Padding`, `Fill`, `Track`, `Width`, `Height`), in points, in
  place of the `Style` class of UI3D; the UI's styles and themes reach these trees with a theme for the scene, later. A
  value set on a control is a change of its entity, and copying the entity copies its tree. `ControlProcessor` places
  each root over its entity's point by the middle of its bottom edge and asks it to draw its tree.
- `Orientation` (`Adamantium.UI.Controls.Panels`) moved here from the UI's controls, under the same name: the 2D panels
  and `StackPanel3D` share it.
