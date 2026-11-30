### Added

- `GameIcons`: the icons a game's component can name in `InspectorComponentAttribute.Icon` - Code, Rotate, Target,
  Flag, Star, Bolt, Heart, Person, Eye, Clock, Sound, Spawn - which the editor draws in the color of the component's
  namespace. A game draws icons of its own in a file its code project names, and its components name their keys the
  same way. A game's component naming neither, or no icon, is drawn as `Code`. `[InspectorComponent(Icon = ...)]`
  names only the icon, the component listed under its namespace.
