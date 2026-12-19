### Added

- A step hook looks at the world as the step about to be solved sees it: `StepActions.RayCast`, `StepActions.CastShape`
  (meshes and height fields met) and `StepActions.SurfaceOf` - a wheel finds the ground under it and what it is made of
  on the thread that steps.
