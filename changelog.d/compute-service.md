### Added

- Compute of no frame: `IGraphicsDevice.SubmitCompute` records effects applied, dispatches and barriers into a command
  buffer of its own and submits it at once, whether any output draws or not; `IsAsideDone` tells when the card is done
  with it.
- Compute services: a service with `IsComputeService` has a compute phase - `EntityService.Compute`, each processor's
  `Compute` - every frame after all services updated and before any draws. One with no output's device gets a device of
  its own when its content loads and lets it go when it unloads.
