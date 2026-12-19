### Added

- `Brotli.Decode` in `Adamantium.Core.Compression`: a Brotli (RFC 7932) decoder of our own, with the static dictionary
  and its transforms. It runs everywhere .NET runs, the browser included, where `BrotliStream` throws
  `PlatformNotSupportedException`.

### Fixed

- WOFF2 fonts failed to load in the browser: `Woff2Parser` unpacked through `BrotliStream` and swallowed its error into
  the typeface's messages. It unpacks through `Brotli.Decode`, and data that is not valid Brotli is an error of its own.
