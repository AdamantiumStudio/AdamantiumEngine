### Added

- `Material.IsPhysicallyBased`: whether the surface is lit physically, so its metalness and roughness count. A change of
  `Lighting` tells it changed.
- A scene file keeps how a shape is lit: `SceneShape.Lighting`, `Metalness` and `Roughness`, written only when they are
  not Blinn-Phong, 0 and 1. Before, a shape lit physically was read back lit by Blinn-Phong.
