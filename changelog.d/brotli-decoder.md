### Added

- `Brotli.Decode` in `Adamantium.Core.Compression`: a Brotli (RFC 7932) decoder of our own, with the static dictionary
  and its transforms. It runs everywhere .NET runs, the browser included, where `BrotliStream` throws
  `PlatformNotSupportedException`.

### Changed

- `PrefixCode.Decode` looks a longer codeword up within its caller, not through a call: a decoding loop keeps what it
  holds in registers. Its tables are built fully optimized from the first call.

### Fixed

- WOFF2 fonts failed to load in the browser: `Woff2Parser` unpacked through `BrotliStream` and swallowed its error into
  the typeface's messages. It unpacks through `Brotli.Decode`, and data that is not valid Brotli is an error of its own.
- `Woff2Parser` unpacked a stream of any size and read a table length that is not a valid UIntBase128 as some other
  length: the stream may unpack to no more than its tables, a stream of another size is refused, and so is such a
  length.
