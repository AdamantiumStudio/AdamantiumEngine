### Added

- `ISunlightFilter`: an entity service of a world that stands between its scenes' directional lights and what they light,
  such as a planet's air. The Forward+ drawing lights a scene by each directional light's colour times what every filter
  lets through to the camera it draws through. A planet's atmosphere uses it to dim the sun and redden it at sunset.
