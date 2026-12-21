namespace Adamantium.Graphics.Vulkan;

/// <summary>How a shared surface's image and timelines came to be.</summary>
internal enum SharedSurfaceKind
{
    InDevice,
    Exported,
    Imported,
    InHostMemory,
    Taken
}
