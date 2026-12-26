### Added

- `CGDisplay.LongerSideOf`: how many pixels a Mac's display itself has along its longer side.
- `IPlayerControlled`: a component of what the player can be in charge of - a vehicle, a crane, a character - with the
  HUD shown meanwhile. `Scene.PlayerControlled` is the one they are in charge of, and `Scene.PutPlayerInChargeOf` puts
  them in charge of another: one in a scene at a time, the rest are left to the game.
- `Scene.FindGameCamera`: the camera a game starts with - the one hung on what the player is in charge of, else the
  first in the scene.
- `InputScheme`: which controls the actions of a map are on, saved in an `.acontrols` file and loaded as an asset.
  `InputActionMap.Scheme` puts one on a map; an action it says nothing of stays where the map has it.
- `Gamepad.Model`: which gamepad it is - an Xbox one, an Elite Series 2, a DualSense and others.
- `Gamepad.WithheldButtons` and `RequestWithheldButtons`: the buttons a system keeps from a program until its user
  allows it, and asking for them. `HidDevice` and `HidAccess` read a Mac's input device past GameController.
- `GamepadHub.Listen`: the gamepads are read for a page that shows what is pressed, with no game running.

### Changed

- In a played scene the third-person camera behind what the player was in charge of goes behind what they take over.

### Fixed

- A camera following an entity stays on it when the orientation cube turns it: it goes round the entity and goes on with
  it. It came off the entity and was left behind as that moved.
