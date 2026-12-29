### Added

- `WorldPose`: where something stands in the world as an exact `WorldPosition` and its turn and scale as a double
  matrix with no translation - `Place`, `Transform`, `TransformNormal`, `ToLocal` and `RelativeTo(origin)`, the frame
  of something near `origin` taken exactly.
- `Transform.GetWorldPose()` and `GetWorldPose(camera)`; `TransformMetaData.World` is the pose worked out for a camera.
- `WorldPosition.FromNanometers`, `NanometersX/Y/Z`, `NanometersAMeter`, `MaxMeters`; `WithX/WithY/WithZ`, one axis
  replaced, the others unchanged; `Remainder(period)`, taken exactly in nanometers; `XText/YText/ZText`, each axis
  as exact invariant text, for an editor to show every digit of.
- `DistanceJoint.WorldAnchor`, the point in the world a joint held to no body is held at, apart from
  `ConnectedAnchor`; `Joint.IsHeldToWorld` and `IsHeldToBody`; `JointRequest.WorldAnchor`.
- `WorldPositionFormatter` for MessagePack; model edits store a world position exactly.

### Changed

- `WorldPosition` is whole nanometers in 128 bits on each axis, about 1.7e29 m either way: exact however far out.
  `ToString` writes its exact meters and `Parse` reads them back exactly, an exponent allowed; out of range or not a
  number throws. `IsFinite` is gone.
- No absolute world matrix is left: `Transform.GetWorldMatrix()`, `GetWorldMatrix(camera)` and
  `GetWorldMatrixF()` are replaced by `GetWorldPose`; `GetWorldMatrixF(origin)` takes the origin it is relative to;
  `CalculateFinalTransform` takes the parent's `WorldPose`; `TransformMetaData.AbsoluteWorld` is `World`, a pose;
  `PhysicsBodyLink.ParentWorld` is a pose. Skinning, physics, picking, captures and the tools work about a nearby
  origin, so a hierarchy a billion kilometers out stands and is drawn as near the origin.
- `CameraBase.LookAt` is split into `LookDirection` and `LookPoint`, a `WorldPosition`; `SetThirdPersonLookAt` takes a
  `WorldPosition`.
- `JointRequest.ConnectedAnchor` is a `Vector3F` on the connected body.

### Fixed

- An entity moved under another owner far out (`Transform.StayInWorldUnder`) moved by tens of kilometers at 1e21 m: it
  holds its exact world position.
- The orientation cube's turn after a jump to an object flew the camera away from anything off the origin: it goes round
  the object's center as far away as it stood, and the last step of the turn is no longer dropped.
