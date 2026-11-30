### Added

- `GameIcons`: the icons a game's component can name in `InspectorComponentAttribute.Icon` - Code, Rotate, Target,
  Flag, Star, Bolt, Heart, Person, Eye, Clock, Sound, Spawn - which the editor draws in the color of the component's
  namespace. A game's component naming none of them, or no icon, is drawn as `Code`. `[InspectorComponent(Icon = ...)]`
  names only the icon, the component listed under its namespace.
