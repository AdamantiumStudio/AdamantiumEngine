### Added

- Surface layers: `SurfaceLayers`, up to four seamless tiles laid over a physically lit material close up -
  `Material.Layers` - each where `Material.LayerWeights` puts it, in the red, green, blue and alpha of that map. A layer
  brightens and darkens the surface's own color, bends its normal and roughens it, so one set serves surfaces of any
  color: a generated ground's grass, earth, rock and snow sharp at your feet however coarse its own maps. Tiles are
  read from the three sides of the mesh's space, by how squarely its normal faces each, laid by the mesh's place in its
  parent - worked out in double, so neighbouring pieces far out run on into each other - and give way to the surface's
  own look between half the set's `FadeDistance` and all of it. Each tile is also read seven times larger, blurred and
  turned, to shade it, so its repeats do not show from afar.
- `Camera.Zenith`: which way is up for a camera's horizon - the world's up unless something, such as a planet under the
  camera, says otherwise. Turning, a turntable orbit and `Level` keep the horizon level by it. A free camera keeps
  looking the same way under a new zenith, only rolled with the zenith's turn about the way it looks - it never spins
  looking straight down, and is never turned over - and one level and right side up, looking no steeper than 60
  degrees, is stood level by it exactly.
- `Camera.Ground`: the lowest point a free camera may stand at, along its zenith. Moved into it, the camera stops where
  its way met it, as against a wall, instead of sliding along; found under it, it is lifted straight up.

### Changed

- A mesh morphing into its coarser level reads its own maps as much coarser as it has morphed, so a terrain piece meets
  its coarser neighbour - whose maps hold half the texels a metre - at the same sharpness instead of along a line.
- `CellStreamer` asks for the roots first, then the cells that look coarsest, whatever their level, instead of every
  coarser level first: a parent still comes before its children, but the ground under an observer no longer waits for
  coarse cells far off.
- A texture made from pixels with more than one level has the levels below the first made from it, as one loaded from a
  picture does, instead of leaving them empty.
- `IGraphicsDevice.CopyIntoTexture(source, target)`: a buffer's texels - a shader's work among them - copied into a
  texture's first level, every level below made from it, outside rendering and aside of any frame
  (`SubmitCompute`) as well: what a generation makes on the card becomes a texture without coming back to the host. A
  buffer not made to be copied from, or smaller than the level, is refused with `ArgumentException`.
