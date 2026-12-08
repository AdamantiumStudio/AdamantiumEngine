### Fixed

- A singleton the container had not made yet, asked for on two threads at once, was made twice: each thread saw none
  made and made its own. It is made once under a lock, and the threads asking meanwhile wait for it and get that one.
  A singleton already made is handed out at once, without resolving its constructor's dependencies again.
- A singleton registered by type a second time after it was made passed as a new registration, beside the first one
  nothing could reach: it is reported as already registered, as it was before it was made.
- Singletons depending on each other, asked for from both ends on two threads at once, waited on each other forever
  once singletons were made under a lock: the container keeps which thread makes which singleton and waits for which,
  and reports the ring as a circular dependency, as on one thread. A singleton asked for again by the thread making it,
  through a chain of its own (the container itself, kept by a service), is reported the same way rather than made again
  until the stack runs out.
