### Fixed

- Code the debugger runs at a stop on macOS and Linux no longer hangs when it uploads to the GPU, as drawing a game
  resized while it stands does. The devices' submissions were held by a named `Mutex`, and on Unix every wait on one
  takes the runtime's process-wide wait lock, which a thread the debugger froze inside a wait of its own still holds.
  They are held by `MainGraphicsDevice.SubmissionLock`, a `Lock` of the main device whose devices share the queues.

### Removed

- `SyncObject`: the named `Mutex` the devices' submissions were held by, replaced by
  `MainGraphicsDevice.SubmissionLock`.
