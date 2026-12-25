### Changed

- `Adamantium.Graphics.Vulkan`, `Graphics.Metal`, `Multiverse`, `Wayland`, `DBus`, `MacOS`, `XInput`, `GameInput` and
  `Pdf` say that they may be trimmed: an application published trimmed takes only what it uses of them. A page in a
  browser has no Metal in its download any more, and only a third of a megabyte of Vulkan.
- `IContainerRegistry` tells the trimmer that it makes the implementations registered with it, so their constructors
  stay in an application published trimmed.
- `InputActions` reads and writes its rebindings with JSON code generated at build time; the JSON is the same.
