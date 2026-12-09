### Added

- A sound can be loaded whole into memory, however long and however it was imported: `Load<SoundData>(path)`, read by
  the new `SoundDataAssetReader` - for what needs every frame at hand, as an instrument's sample. `Load<Sound>` streams a
  long one as before. `BakedSound.ReadWhole` reads an imported sound so.
