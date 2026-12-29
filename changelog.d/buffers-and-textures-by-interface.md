### Changed

- Buffers and textures are held by their interfaces throughout: `Material`'s maps, `Skybox.Texture`, `SpriteBatch.Draw`,
  `GrowingTextureArray.Texture`, `ColorBitmapAtlas.Texture`, `Texture.GetLevelTexture`, `NoiseVolume.Make`,
  `HostFrameSlots.Import` and `ImportedFrameRing` give and take `ITexture` and `IBuffer`. A variable declared as
  `Texture` or `Buffer` that is filled from one of them becomes `ITexture` or `IBuffer`; `Assets.Load<Texture>`,
  `Texture.New` and `Buffer.New` stay as they are.
- `ITexture` and `IBuffer` tell `IsRetired` and `DeviceMemoryBytes`; `IBuffer` has `SetDataAside`, and `ITexture`
  `GetLevelTexture`.
