### Fixed

- On AMD's cards a texture whose levels are drawn into could have a square of 8 by 8 pixels of one level spoiled by
  drawing into another: glass over a window showed it as a dark square. Such a texture is no longer compressed there.
- After `CopyRegion` the source may be read by the rendering that goes on into it, not only written: the barrier left
  the read out, and the validation layer told of it.
- A main device that cannot be made - the card lacks an extension asked for - disposes the Vulkan instance made for it.
