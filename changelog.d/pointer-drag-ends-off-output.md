### Fixed

- A drag of a handle or an icon let go in the same frame as the pointer leaves the view now ends where it was dropped.
  Before, the tools skipped that frame's release, and the next press - say, as the pointer came back - took the drag up
  again and moved the entity to where it was pressed.
