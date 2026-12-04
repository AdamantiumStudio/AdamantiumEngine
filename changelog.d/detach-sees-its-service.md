### Fixed

- A tool replaced in the middle of a drag threw a `NullReferenceException`. Now the drag ends there, and what it changed is
  told as an edit. A processor is told it is detached while it still has its service, as it is told once attached.
