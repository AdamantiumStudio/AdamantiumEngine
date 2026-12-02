### Changed

- A scene shows one skybox at a time: enabling a `Skybox` disables the scene's other skyboxes, so a game switches the
  sky by enabling the one it wants. A scene given several enabled at once - loaded so, or a tree with one put into it -
  still shows the first of them, and the log says so.
