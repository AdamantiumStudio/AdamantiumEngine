### Fixed

- On an iPad in silent mode an application that plays sound was not heard. Pulsar puts it into the category
  `AVAudioSessionCategoryPlayback` in place of the system's default, `SoloAmbient`; an application that is to be mute in
  silent mode sets another, such as `AVAudioSessionCategoryAmbient`.
