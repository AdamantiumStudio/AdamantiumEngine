### Fixed

- On an iPad in silent mode an application that plays sound was not heard. Pulsar puts it into the category
  `AVAudioSessionCategoryPlayback` in place of the system's default, `SoloAmbient`; an application that is to be mute in
  silent mode sets another, such as `AVAudioSessionCategoryAmbient`.

### Added

- `Adamantium.IOS`: how long and how the keyboard on the display moves (`UIKeyboard.DurationOf`, `CurveOf`), views moved
  along with it (`UIView.AnimateFrame`) and clipped (`SetClipsToBounds`), how far a pan went since it began
  (`UIPanGestureRecognizer.TranslationIn`).
