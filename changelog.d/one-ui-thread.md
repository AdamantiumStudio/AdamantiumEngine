### Added

- What an application loop on the main thread needs from the system: `Messages.MsgWaitForMultipleObjectsEx`,
  `SetTimer` and `KillTimer` on Windows; `NSDate.SinceNow` and `CFRunLoopTimer` - a timer that fires only while AppKit
  runs a loop of its own, the mouse tracked or a modal panel up - on macOS.
