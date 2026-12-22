using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

/// <summary>A buffer as Metal has it: every buffer of a Metal device is made by <see cref="MetalGraphicsDevice"/>.</summary>
internal static class BufferInMetal
{
    extension(IBuffer buffer)
    {
        public MetalBufferImplementation Metal => (MetalBufferImplementation)buffer.Implementation;
    }
}
