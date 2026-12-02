### Fixed

- Adamantium.UniverseHost: a game debugged could hang for good after a number of stops. Let go on, the host waited for
  its drawing where the game stood to end first; a drawing that allocated could wait for a collection the threads the
  debugger held kept from running, so neither ever went on. `GoOnAsync` is answered at once now; the drawing ends as
  soon as it can, and may end beside the game's first step.

### Removed

- Adamantium.UniverseHost: `DrawingWatch`, which only that wait used.
