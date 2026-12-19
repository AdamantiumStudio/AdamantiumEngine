### Added

- `VolumetricFire`, a component that burns a fire in a box: the Forward+ pass marches each pixel's ray through the box,
  where layers of rising, warped noise make the flame - wide and white-hot at its base, red tongues torn off
  above, the nearer flame hiding the farther. It has real depth from every side, the camera inside it too. Its fields
  are its size, brightness, rise speed, noise scale, detail, turbulence and seed; `IVolumetricFire`
  (`Adamantium.Graphics.VisualEffects`) draws it from an `IVolumetricFireSettings`. It stands on its entity, rising
  along -Y, and fades out before its box's faces. Its noise is read from a volume made once, layers stop once the rest
  could not change a point, and layers finer than a pixel fade to their average: a close-up fire over a whole
  1600x1000 frame costs about 5 ms, more detail barely more.
- `Lightning`, a component that strikes from its entity to a point again and again: each strike a new channel, broken
  by midpoint displacement and branching thinner and dimmer toward the ground, its leader running down before the
  return strokes flash and fade. Its fields are its target, thickness, brightness, color, jaggedness, branching, glow
  width, interval, strokes and seed; `ILightning` draws it from an `ILightningSettings`, and `Strike` strikes at once.
- `VolumetricFire`, `Lightning` and `ParticleEmitter` name icons of their own for the editor.

### Fixed

- A 3D texture made from bytes gets every slice: the copy into it covered only the first.
