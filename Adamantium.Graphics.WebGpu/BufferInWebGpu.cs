using System.Runtime.Versioning;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU side of a buffer this back end made.</summary>
[SupportedOSPlatform("browser")]
internal static class BufferInWebGpu
{
    extension(IBuffer buffer)
    {
        public WebGpuBufferImplementation WebGpu => (WebGpuBufferImplementation)buffer.Implementation;
    }
}
