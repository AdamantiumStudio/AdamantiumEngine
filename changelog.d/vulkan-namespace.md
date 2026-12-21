### Changed

- The Vulkan back end's types are in the namespace of their assembly: `Adamantium.Graphics.Vulkan`
  (`GraphicsDeviceFactory`, `SharedSurface`, `SharedSurfaceProducer`, `HostMemorySurfaceProducer`,
  `GraphicsDeviceExtension`, `ShaderPrecompiler`, `ShaderBinaryCache`, `ShaderCompileStats`, the descriptor managers and
  the memory allocator), and its pass shaders in `Adamantium.Graphics.Vulkan.Effects`. A project that names them adds
  `using Adamantium.Graphics.Vulkan;`.
