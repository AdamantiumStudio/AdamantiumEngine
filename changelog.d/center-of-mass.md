### Added

- A rigid body's center of mass can be placed by hand: `RigidBody.HasCenterOfMass` and `RigidBody.CenterOfMass`, in the
  entity's own axes, in place of its colliders' middle by volume - which is right for a solid of one stuff and high
  for a truck, whose cab and bed are mostly air. The body still turns as its colliders' shapes have it. Scenes write it
  as the body's `CenterOfMass`, a model's edits keep it, and the physics takes it as `BodyDescription.CenterOfMass`,
  `BodySettings.CenterOfMass` and a center given to `SetMass`.
  `RigidBody.ComputedCenterOfMass` tells where the physics puts it either way.
- A selected dynamic body shows its center of mass in the scene, in front of the body: `CenterOfMassHandles`, which the
  pointer tools bring as they do a light's handles. Dragged where the tool has no handles of its own, it places the
  center by hand; the body stays where it is, and `EditedState.Body` undoes it.
- `EntityIcons.SetLook` shows the marked entities of an icon key by a look of their own in place of an empty entity's
  axes.
