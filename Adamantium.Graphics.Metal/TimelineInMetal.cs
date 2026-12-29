using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

/// <summary>A timeline as Metal has it: every timeline of a Metal device is made by <see cref="MetalGraphicsDevice"/>.</summary>
internal static class TimelineInMetal
{
    extension(TimelineSemaphore timeline)
    {
        public MetalTimelineImplementation Metal => (MetalTimelineImplementation)timeline.Implementation;
    }
}
