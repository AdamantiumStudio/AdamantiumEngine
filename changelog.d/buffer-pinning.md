### Added

- `Utilities.IsCopiedAsIs<T>()`: whether a struct lies in native memory byte for byte as in managed memory.

### Fixed

- `Buffer.GetData(ref TData)` left the caller's struct as it was: it pinned a boxed copy and read the buffer into that.
  It reads into the struct itself.
- `Buffer.SetData(TData[], startIndex)` with no element count read past the array's end, as many elements as the array
  has from `startIndex`; it writes those from `startIndex` to the end, a count past the array's end throws
  `ArgumentOutOfRangeException`, and no elements upload nothing.
- `Buffer.GetData` and `SetData` of an array or a struct no longer leave it pinned for good when they throw - as
  `GetData` does for a buffer the CPU cannot read. A type that holds references, or a bool or char that is marshaled,
  is refused with `ArgumentException`, as before.
