### Fixed

- A singleton the container had not made yet, asked for on two threads at once, was made twice: each thread saw none
  made and made its own. It is made once under a lock, and the threads asking meanwhile wait for it and get that one.
  A singleton already made is handed out at once, without resolving its constructor's dependencies again.
- A singleton registered by type a second time after it was made passed as a new registration, beside the first one
  nothing could reach: it is reported as already registered, as it was before it was made.
