### Added

- `SharedSurface.HasFrameDone` and `AskFrame`: a consumer learns whether the card has done a new frame, and asks for the
  next, without drawing one of its own.
- `ForwardPlusRenderingProcessor.AntiAliasing`: the edges of a high dynamic range scene smoothed by the output's samples,
  by the frames before (temporal, which costs less than samples where much of the scene is leaves), or not at all. What
  moves by itself is looked up where it was, and what was hidden is taken mostly from the frame, so nothing leaves a
  trail. Ribs and edges thinner than a pixel do not flash. Light that changes little by little, as on a road seen from
  another side, is as bright as it should be at each moment. A shadow that goes over a road leaves no faint copies of
  itself behind.
- `ForwardPlusRenderingProcessor.SceneShare`: smoothed by the frames before, a scene may be drawn with fewer pixels than
  the frame has; those frames fill in the rest. What is drawn over the scene has all of the frame's pixels.
- `ForwardPlusRenderingProcessor.HasOwnMotion` and `DrawOwnMotion`: a derived processor tells how far what it draws its
  own way moved, such as leaves in the wind, so that it is not smeared.
- `ForwardPlusRenderingProcessor.GroundUnderView`: a derived processor names what the view goes along with where that
  moves by itself, such as a planet, so that a picture gathered from many frames is as smooth there.
- `ShadowQuality`: how many cascades the sun's shadow has, how fine they are and how often the far ones are drawn anew,
  from none to the highest.
- `Camera.ClipShift`: the view shifted by a part of a pixel.
- `ForwardPlusRenderingProcessor.DrawOverScene`: what a derived processor draws over the whole scene, such as rain.
