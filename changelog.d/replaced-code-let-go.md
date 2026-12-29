### Added

- `Adamantium.Core.Reflection.TypeCache<T>`: values by type that never keep a type of unloadable code alive. It was the
  MVVM library's own; it now also takes values of any type, adds without replacing (`TryAdd`) and clears.

### Fixed

- A game's code replaced in the editor was never unloaded once it had a language file or a component on an entity:
  `Languages` held its tables, its languages and the translations of its tables, and a scene's component index its
  component types. They now go with the code, and its languages leave `Languages.Available`.
