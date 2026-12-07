### Added

- The base of the 2D controls is in `Adamantium.UI.Core`, moved from the UI's controls library (its namespaces below):
  `UIComponent`, `ObservableUIComponent`, `MeasurableUIComponent`, `InputUIComponent`, `TemplatedUIComponent`,
  `Control`, `ContentControl` and `ContentPresenter`, with what they stand on - parked visuals, content transitions,
  their automation peers, `PlacementMode`, `ContextMenuOpeningEventArgs` and the interfaces they reach the controls
  through (`IContextMenu`, `IScrollViewer`, `ITextBlock`, `IFocusRingHost`).
- `IContentControl.ContentTemplate` and `ContentTemplateSelector`: the template a content control shows its content
  through, read through the interface.
