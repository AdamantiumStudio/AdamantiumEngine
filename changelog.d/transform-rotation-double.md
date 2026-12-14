### Changed

- `Transform.Rotation` and `Transform.PivotRotation` are `Quaternion<double>`, and so are `TransformState`'s,
  `ScenePlacement.Rotation` and `SetPose`'s turn. A float turn is off by ~3e-8 rad, which puts a child 10 000 km out
  0.3 m from where it should be; a double turn keeps it to a micrometre. Scene files write the turn in double; a turn
  written in float is made whole in double as it is read, so it is written back in full once.
  `Transform.Angles`, scale and a camera's own `Rotation` stay float.
- The handles' vectors into a parent's axes are double (`Handles.ToParent`), so a dragged turn is made in double.
