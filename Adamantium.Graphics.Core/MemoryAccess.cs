using System;

namespace Adamantium.Graphics.Core;

/// <summary>Kinds of memory reads and writes a barrier orders; values match VkAccessFlagBits2.</summary>
[Flags]
public enum MemoryAccess : ulong
{
    None = 0,
    IndirectCommandRead = 1,
    IndexRead = 2,
    VertexAttributeRead = 4,
    UniformRead = 8,
    InputAttachmentRead = 16,
    ShaderRead = 32,
    ShaderWrite = 64,
    ColorTargetRead = 128,
    ColorTargetWrite = 256,
    DepthStencilTargetRead = 512,
    DepthStencilTargetWrite = 1024,
    TransferRead = 2048,
    TransferWrite = 4096,
    HostRead = 8192,
    HostWrite = 16384,
    MemoryRead = 32768,
    MemoryWrite = 65536,
    ShaderSampledRead = 4294967296,
    ShaderStorageRead = 8589934592,
    ShaderStorageWrite = 17179869184
}
