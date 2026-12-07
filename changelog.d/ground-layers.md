### Added

- Surface layers: `SurfaceLayers`, up to four seamless tiles laid over a physically lit material close up -
  `Material.Layers` - each where `Material.LayerWeights` puts it, in the red, green, blue and alpha of that map. A layer
  brightens and darkens the surface's own color, bends its normal and roughens it, so one set serves surfaces of any
  color: a generated ground's grass, earth, rock and snow sharp at your feet however coarse its own maps. Tiles are
  read from the three sides of the mesh's space, by how squarely its normal faces each, laid by the mesh's place in its
  parent - worked out in double, so neighbouring pieces far out run on into each other - and give way to the surface's
  own look between half the set's `FadeDistance` and all of it.
- `IGraphicsDevice.CopyIntoTexture(source, target)`: a buffer's texels - a shader's work among them - copied into a
  texture's first level, every level below made from it, outside rendering and aside of any frame
  (`SubmitCompute`) as well: what a generation makes on the card becomes a texture without coming back to the host. A
  buffer not made to be copied from, or smaller than the level, is refused with `ArgumentException`.
