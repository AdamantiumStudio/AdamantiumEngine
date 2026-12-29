### Fixed

- A pass that lights its vertices reads the frame's own shadows, lights and environment: the vertex stage waits for them
  as the fragment and compute stages do.
