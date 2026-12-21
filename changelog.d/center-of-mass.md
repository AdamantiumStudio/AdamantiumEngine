### Added

- A rigid body's center of mass can be placed by hand: `RigidBody.HasCenterOfMass` and `RigidBody.CenterOfMass`, in the
  entity's own axes, in place of its colliders' middle by volume - which is right for a solid of one stuff and high
  for a truck, whose cab and bed are mostly air. The body still turns as its colliders' shapes have it. Scenes write it
  as the body's `CenterOfMass`, a model's edits keep it, and the physics takes it as `BodyDescription.CenterOfMass`,
  `BodySettings.CenterOfMass` and a center given to `SetMass`.
