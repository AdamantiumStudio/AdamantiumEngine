using System;

namespace Adamantium.Graphics.Core;

/// <summary>The stages of the pipeline a shader runs in; values match VkShaderStageFlagBits.</summary>
[Flags]
public enum ShaderStages : uint
{
    None = 0,
    Vertex = 1,
    TessellationControl = 2,
    TessellationEvaluation = 4,
    Geometry = 8,
    Fragment = 16,
    Compute = 32,
    Task = 64,
    Mesh = 128,
    RayGeneration = 256,
    AnyHit = 512,
    ClosestHit = 1024,
    Miss = 2048,
    Intersection = 4096,
    Callable = 8192
}
