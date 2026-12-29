### Fixed

- Vulkan: the depth buffer a frame begins with was cleared without waiting for the frame before to finish writing it,
  and a target drawn into anew without waiting for its last drawing where nothing had read it since.
- Vulkan: a texture bound or numbered while it was still drawn or copied into had that layout written into its
  descriptor, which shaders cannot read it in.
- Metal: state a rendering or an encoder was already in was set again: the raster state one field at a time, the depth
  test, the scissor of the whole target and the compute pipeline. A draw now sets only what differs from the last one's.
