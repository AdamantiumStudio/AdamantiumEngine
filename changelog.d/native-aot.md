### Added

- `[GeneratedFormatters]` on a partial class has the formatters of MessagePack for the types it names, and for all they
  hold, written at build time: each member by its name, as `ContractlessStandardResolver` writes it, with no code made
  while the application runs. What cannot be written so is an error of the build.
- `EnumValues` and `AssemblyReferences`: the values of an enum known only while running, and what an assembly refers to,
  in an application compiled ahead of time (NativeAOT) too.

### Changed

- Models, their edits and the sources of assets are read and written by code generated at build time, not made at the
  first file. The files are the same; the first model of a run opens in about half the time.
- Compiled effects, vertex structures, the parsing of values and the properties a binding reads work in an application
  compiled ahead of time: the MVVM generator tells of the members a path reads off a generic over a value type, such as
  the `X` of a `Vector2<double>`.
- The inputs of a vertex structure come in the order its fields lie in memory, not in the order they are declared; the
  two part only in a structure laid out by hand.

### Removed

- `ListSubclassFormatter` and `DictionarySubclassFormatter`: the generated code took their place.
