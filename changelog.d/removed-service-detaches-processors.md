### Fixed

- A service taken out of the world unloaded its processors but never detached them, so none ran its own cleanup
  (`OnDetached`). An output's rendering, removed with the output, kept the scene's controls in its overlay, and
  `ForwardPlusRenderingProcessor` kept its helper processors attached. Now the service is unloaded and then detaches its
  processors itself (`IEntityService.DetachProcessors`), the last first.
