### Added

- A sound can be loaded whole into memory, however long and however it was imported: `Load<SoundData>(path)`, read by
  the new `SoundDataAssetReader` - for what needs every frame at hand, as an instrument's sample. `Load<Sound>` streams a
  long one as before. `SoundAsset.ReadWhole` reads an imported sound so.

### Changed

- `BakedSound` is renamed `SoundAsset`: what it is, a sound in its asset file, not how it got there.
