### Added

- `SharedSurface.HasFrameDone` and `AskFrame`: a consumer learns whether the card has done a new frame, and asks for the
  next, without drawing one of its own.
- `ForwardPlusRenderingProcessor.AntiAliasing`: the edges of a high dynamic range scene smoothed by the output's samples,
  by the frames before (temporal, which costs less than samples where much of the scene is leaves), or not at all. What
  moves by itself is looked up where it was, and what was hidden is taken from the frame alone, so nothing leaves a
  trail. Ribs and edges thinner than a pixel do not flash.
- `ForwardPlusRenderingProcessor.HasOwnMotion` and `DrawOwnMotion`: a derived processor tells how far what it draws its
  own way moved, such as leaves in the wind, so that it is not smeared.
- `ShadowQuality`: how many cascades the sun's shadow has, how fine they are and how often the far ones are drawn anew,
  from none to the highest.
- `Camera.ClipShift`: the view shifted by a part of a pixel.
- `ForwardPlusRenderingProcessor.DrawOverScene`: what a derived processor draws over the whole scene, such as rain.
