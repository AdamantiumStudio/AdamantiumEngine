### Fixed

- A point or spot light on what lies farther from the camera than `ForwardPlusRenderingProcessor.ClusterFar` came and
  went by whole tiles of the screen: such a pixel reads the last slice's list, and that was made for a box ending at
  the far. The last slice now reaches as far as anything is seen, so its tiles list the lights that reach them there.
