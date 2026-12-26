### Added

- `VoicePlace.Occlusion`: how much of a voice in space is blocked from the listener by what is in its way, 0 for nothing and
  1 for all of it. The mixer hands it to the engine's `ISpatializer` in `SpatialBlock.Occlusion`; the spatializer decides
  how a voice from behind a wall sounds.
- `AudioProcessor.OcclusionOf`: a processor inheriting it says how much of a source is blocked from the listener. A change is
  eased over a fifth of a second, and a source begun behind a wall is heard so from its first sample.
- `GameUniverse.CreateAudioService`: a universe derived from it attaches audio processors of its own.
- `EntityQueryFilter.MeetsEachPart` and `QueryFilter.MeetsEachPart`: a ray asked for every hit gives each collider of a
  body it meets, not the body's nearest alone.
- `IPhysicsService.TryFindLayer`: a layer by its name, without naming one that is not there.

### Fixed

- Physics queries met nothing in the first frames of a world: the bodies it began with reached them only once the
  simulation's thread had stepped. They are there as the simulation starts.
