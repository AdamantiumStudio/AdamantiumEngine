### Added

- An effect can mark what changed its look where it stands, such as water with waves on it, with how much of the frame it
  takes, in the motion drawn for `AntiAliasing.Temporal`: the frames before left a fine pattern of dots on it.
- `IBuffer.GetData` fills a span, from an offset in the buffer on.

### Fixed

- `AntiAliasing.Temporal` leaves no pattern of dots where light grows smoothly, as over clouds or a far sea, while the
  picture stands.
- Looking up a texture's number in the Metal backend allocates nothing.
