### Fixed

- The collider of what is selected no longer shows its hidden edges through whatever stands in front of it: they are
  drawn dimmed through the entity's own meshes only - a ground's collider under the ground's mesh, a model's collider on
  its root under its parts' meshes - and a car in front of a selected slab is no longer crossed by the slab's far and
  lower edges.
