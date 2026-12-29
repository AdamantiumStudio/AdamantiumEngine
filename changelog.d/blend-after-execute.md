### Fixed

- Blended draws after an executed recording draw again on AMD. On an RX 5700 XT (driver 26.11.2) a blended draw after
  `vkCmdExecuteCommands` drew nothing until some draw without blending had run, so the editor's orientation cube vanished
  behind a scene UI root. The first draw after an execute is now preceded by a draw of no vertices without blending.
  This is a workaround: remove it once the driver is fixed.
