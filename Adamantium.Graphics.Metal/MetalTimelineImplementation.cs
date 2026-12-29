using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>A timeline on Metal: a shared event, which the queue signals.</summary>
internal sealed class MetalTimelineImplementation(Device device, MetalReleases releases) : ITimelineImplementation
{
    public SharedEvent Event { get; } = device.NewSharedEvent();

    public ulong Value => Event.SignaledValue;

    public void Dispose() => releases.Add(Event);
}
