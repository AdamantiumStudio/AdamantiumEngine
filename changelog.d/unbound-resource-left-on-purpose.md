### Added

- `GraphicsResource.UnboundResource`: put in an effect's resource parameter, it says the pass leaves it empty on purpose,
  because its shader does not read it there. The pass reads the stand-in descriptor without reporting it, and
  `ResourcesBound` stays true. A parameter never set, or set to `null`, is still reported once as not bound, so a
  forgotten binding stays visible.
