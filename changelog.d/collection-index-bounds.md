### Fixed

- `AdamantiumCollection<T>`'s indexer read and wrote its storage, which is larger than the collection: an index past
  `Count` gave a default, or the stale slot of a removed item, where its contract says `ArgumentOutOfRangeException`.
  It now refuses an index outside the items, read or written.
