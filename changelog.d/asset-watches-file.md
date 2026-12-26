### Added

- An asset's file watched: `AssetLoadOptions.WatchesFile` on a cached load. When the file is written again, the asset
  service lets go of its copy and raises `IAssetService.AssetChanged` (`AssetChangedEventArgs`: the asset's type, name
  and file) once for the burst of writes, and the next load reads the file again. The copy already handed out stays its
  holder's. One watcher per folder, let go once nothing watched is in it.
- `HeightFieldCollider.OutlineStep`: the shown outline draws the lines of every so many rows and columns, each through
  every sample along it - a far piece of ground's grid readable rather than a fill; the collider keeps every cell.

### Changed

- A click or a frame on a generated entity (`Entity.IsTransient`), such as a piece of terrain, selects the nearest
  lasting entity it stands under (`Selection.GetClickTarget`), never the piece itself.
