### Added

- `LaunchSection` and `LaunchSections`: the sections of a game project's settings a game is started with, each under
  the name its part reads it by and laid out as that part writes it. The engine carries them unread;
  `LaunchSections.Of(world)` holds them, and each part takes its own with `TryGet`.
- `IOverFrameDrawing`: an entity service draws over the frame `ForwardPlusRenderingProcessor` has drawn, after the tone
  mapping, reading a copy of the frame. The frame is copied only while one of them draws over it.
- `FrameOverlayProcessor`: the rendering processor that draws them, attached and detached with
  `ForwardPlusRenderingProcessor` and run right after it, before the editor's tools.
- `OverTargetDrawing.DrawOverTarget`: one triangle over the whole target, as the rendering processors draw it, for
  anything drawing with a device.

### Changed

- `UniverseLaunch.ProjectPhysicsPath` is gone; `UniverseLaunch.Sections` carries the project's settings to the game,
  and the host sets them into the world before the game starts.
- `PhysicsService` takes the project's physics from the section named `ProjectPhysics.SectionName` as the game starts,
  when there is one; a section it cannot read is said in the log and the physics stays as it was.
- `IGraphicsDevice.CopyIntoLayer` copies from any texture, not only a render target.
