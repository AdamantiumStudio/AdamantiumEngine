### Added

- The base of the UI moved here from the UI's repository, as it was: `Adamantium.UI.Core` (the element tree, the
  property system, layout, input, styles, bindings, resources, the AUML runtime loader), `Adamantium.UI.Markup`,
  `Adamantium.Navigation` and the source generator `Adamantium.UI.EventGenerators`, now a package of its own (an
  analyzer). Their namespaces stay; their packages come with the engine's version. It is the base the scene's controls
  (`Adamantium.UI3D`) are to stand on.
- CI runs the UI's tests - the suites and filters of the UI's own CI - against the engine of the pull request, the UI
  taken from its branch of the same name when there is one, else from main.
