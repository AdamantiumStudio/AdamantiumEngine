### Fixed

- A third-person camera in a scene file keeps how far it stands from what it follows (`Distance`): read back, it no
  longer sits in the middle of its subject.
- A third-person camera read from a scene file looks at what it follows, as one hung under it in the editor does: it
  looked at a point of the world it was made with, and so the wrong way.
- A camera hung on what it follows stays where the move tool or an edit of its position puts it: how far it is becomes
  its orbit's radius and the way to it the orbit's angle, still looking at its subject. It was put straight back.
- A camera orbiting what it follows is steady: it catches up with its subject's turn and its rise and fall over
  `Camera.Steadiness` seconds (0.35 by default; 0 holds it fast), so a car rocking and bouncing on its springs no longer
  shakes the view, while it is followed round corners and up slopes and never left behind.
