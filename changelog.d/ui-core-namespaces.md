### Changed

- The base of the controls takes `Adamantium.UI.Core`'s namespaces: `UIComponent` through `Control`, `ContentControl`,
  `ContentPresenter`, their helpers, `IContextMenu`, `IScrollViewer`, `PlacementMode`, `ContextMenuOpeningEventArgs`
  and `Orientation` are in `Adamantium.UI.Core.Controls`; their automation peers in `Adamantium.UI.Core.Automation`;
  `ITextBlock` in `Adamantium.UI.Core.Text`. Code that used them adds `using Adamantium.UI.Core.Controls;`.
