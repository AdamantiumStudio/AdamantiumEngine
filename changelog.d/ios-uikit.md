### Added

- `Adamantium.IOS`: UIKit for an application on an iPad - the application and its scene, windows and views, touches,
  gestures of a trackpad, keys, text input, the pasteboard, the screen.
- `Adamantium.Apple`: run loops and their sources, `CADisplayLink`, `NSDictionary`, `NSNumber`, `NSSet` and
  notifications.
- Pulsar plays to the device of an iPad.
- The fonts of iOS are found.

### Changed

- A face of a collection (`.ttc`) is read without those of the collection that have glyphs of their own, often a dozen,
  each as large as the one asked for. `TypefaceStore.LoadInBackground` takes a `FontFace`, not a path, and `GetFont` and
  `TryGetFont` give its font; the latter replaces `TryGetTypeface`.
- A typeface takes less memory, its kerning above all: an Arabic one of 53,000 glyphs 120 MB, not 221.

### Fixed

- Arabic text on macOS was written in Nastaliq, the hand of Urdu, whose family comes first by the alphabet: it is
  written in the system's own Arabic now, as Hebrew, Armenian, Georgian, Thai, Devanagari, Bengali, Gujarati and Telugu
  are in theirs.
- Dashes and dots beside letters on a card that gives a new texture memory as it was left, an iPad's: the atlas of
  letters is empty where no letter lies.
