### Fixed

- In a high dynamic range frame, `ForwardPlusRenderingProcessor` drew the selected colliders' outlines, the wireframes
  and a selected environment capture's box with no alpha, so the tone curve laid none of them over the output: they did
  not show. The lines are drawn opaque.
