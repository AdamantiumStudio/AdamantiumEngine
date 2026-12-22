using System;
using System.Runtime.Versioning;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>A WebGPU buffer whose memory goes as it is disposed.</summary>
[SupportedOSPlatform("browser")]
internal sealed class OwnedGpuBuffer(GpuBuffer handle) : IDisposable
{
    public GpuBuffer Handle { get; } = handle;

    public void Dispose()
    {
        if (Handle.IsDisposed)
        {
            return;
        }

        Handle.Destroy();
        Handle.Dispose();
    }
}
