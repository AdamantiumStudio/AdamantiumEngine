### Changed

- `IGraphicsDevice.CopyIntoTexture` fills a texture of three dimensions as well, slice after slice, with the smaller
  levels it has, and what it filled can be read by a compute shader in the same frame.
