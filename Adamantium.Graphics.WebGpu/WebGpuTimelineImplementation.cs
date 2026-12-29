using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

/// <summary>A timeline on WebGPU: its one queue works in the order of submits, so a signal is there at once.</summary>
internal sealed class WebGpuTimelineImplementation : ITimelineImplementation
{
    public ulong Value { get; set; }

    public void Dispose()
    {
    }
}
