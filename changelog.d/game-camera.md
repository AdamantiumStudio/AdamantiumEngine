### Added
- A camera is marked as the one a game is seen through: `Camera.IsGameCamera`, one of a scene's at a time, saved with
  the scene. With none marked the game starts as before: with the camera of what the player is in charge of, else the
  scene's first. Set while the game plays, `Scene.GameCamera` switches what it is seen through;
  `Scene.GameCameraChanged` tells of it.
