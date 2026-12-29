### Changed

- `ITexture` is `IDisposable`, as `IBuffer` is: a texture held by its interface goes into a `using` or to
  `AddToDeferDisposeQueue` without a cast.
- `IBuffer.SetData` takes a `ReadOnlySpan<T>` too.
