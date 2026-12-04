### Added

- An asset's file watched: `AssetLoadOptions.WatchesFile` on a kept load. When the file is written again, the asset
  service lets go of its copy and raises `IAssetService.AssetChanged` (`AssetChangedEventArgs`: the asset's type, name
  and file) once for the burst of writes, and the next load reads the file again. The copy already handed out stays its
  holder's. One watcher per folder, let go once nothing watched is in it.
