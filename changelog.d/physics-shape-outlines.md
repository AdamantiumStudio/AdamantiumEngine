### Added

- A shape the physics takes an entity for without a `Collider` on it can be shown among the colliders, in a color of its
  own: `ForwardPlusRenderingProcessor.OutlineWithoutCollider`.

### Changed

- The outline of what is selected and of what is under the pointer draws its meshes once, not nine times: into a mask, the
  band then found from it pixel by pixel. Selecting a heavy model no longer slows a scene down.

### Removed

- `BasicEffect`'s `OutlineInstanced` and `SkinnedOutlineInstanced` passes and its `outlineStep`: `OutlineEffect` draws
  the band.
