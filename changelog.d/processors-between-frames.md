### Changed

- `EntityService.AttachProcessor` and `DetachProcessor` of a service in a running world take effect before its next
  frame, as services themselves join and leave between frames; before the world runs they act at once, as they did. A
  processor that fails to attach between frames is logged. `SyncProcessors`, of a service and of `EntityServiceManager`,
  does it: a universe calls it as its frame starts, and whatever drives a world of its own is to call it so too.

### Fixed

- A processor attached or detached while the world was drawn on another thread lost the frame with "Collection was
  modified", and could be released while it was still being drawn.
