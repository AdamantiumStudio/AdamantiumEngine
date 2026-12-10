### Added

- `ISunlightFilter`: an entity service of a world that says how its scenes' directional lights reach what they light.
  It gives each light's direction and colour as a camera gets them - a star shines from where it stands - and the air
  the light goes through (`SunlightAir`). The Forward+ drawing lights every point by what comes through that air to it,
  so the ground along the line of sunset is red, seen from a hill or from orbit.
