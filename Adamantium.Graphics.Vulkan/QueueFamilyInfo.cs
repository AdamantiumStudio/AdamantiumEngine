using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>One family of queues of a physical device: its index, how many queues it has and what they run.</summary>
internal sealed class QueueFamilyInfo
{
    public uint FamilyIndex { get; set; }

    public uint Count { get; set; }

    public QueueFlagBits Type { get; set; }
}
