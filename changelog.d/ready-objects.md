### Added

- `Prefab`: an entity with all it holds, saved in a file of its own (`.aprefab`) and put in any scene any number of
  times. `Prefab.Capture` makes the file's contents of an entity, `Prefab.LoadAsync` reads it, `SceneBuilder.MakeApart`
  makes a copy to be placed, and `PrefabCopy` on a copy's root says which prefab it is of.
- A scene file writes of each copy of a prefab only what it has otherwise (`SceneFile.Prefabs`, `SceneFile.Fold`): a
  setting changed in the prefab changes in its copies, and what a copy has of its own stays.
- `SceneBuilder.Remake` makes the copies standing in a scene what their prefab has now, their entities the same;
  `Prefab.FindChanges` says what a copy has otherwise, `SceneBuilder.MakeOriginal` what it would be without that.
- `IAssetService.NameOf`: the name a file loads by, its path in the content folder that holds it.
- A prefab's file is an asset of a kind of its own (`AssetKind.Prefab`), its picture a `.png` beside it.
- `CameraBase.IsFarInfinite`: whether a camera has no far plane; let go, it has the one it had before.
- `StepActions.SetPose`: a step's hook puts a body at a pose at once, as a vehicle is stood on its wheels.
- `PhysicsSimulation.Start(followsFrames: true)`: its thread steps by the time each `Update` gives it, a frame ahead of
  what is drawn, not by its own clock.

### Changed

- A camera locked behind its subject keeps the horizon level: a car on a slope, on its side or on its roof no longer
  leans the view, which follows only the way the car faces. A roll saved with it is taken out.
- A scene file's format version is 3.
- A camera sees infinitely far unless told otherwise: `CameraBase.ZFar`, `SceneCamera.Far` and a camera added in the
  editor. A scene file writes it as `INF`, and one that says nothing of it means that, not 1000 m.
- A game's physics steps by its frames' time: where frames run a few at once and then wait, a body followed by a camera
  is drawn as evenly as the camera moves, not in jerks.
- A frame shown in a panel of the UI is prepared while the card draws the one before, and waits for the one before that
  (`ISharedSurfaceProducer.WaitUntilShown`): on a busy card more were queued ahead, waited there and came out late.

### Fixed

- A camera orbiting its subject and looking down on it leaned to a side as it was moved round by the move tool.
- An application closed after its graphics card was lost crashed on its way out, when it had taken a picture of an
  entity or a scene before: `ScreenshotRenderingService` waited for the frames of the device gone.
- An entity pasted from a copy had the ids inside its components' settings still naming the entities it was copied from:
  a vehicle's wheels, say. They name the pasted ones.
- Closing an application or a scene could reset the graphics card, for every program on the computer: a universe
  stopping let its buffers and textures go while the card still drew its last frame. It waits for the frame first.
