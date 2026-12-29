namespace Adamantium.Graphics.Core;

/// <summary>What kind of graphics card an adapter is; values match VkPhysicalDeviceType.</summary>
public enum GraphicsAdapterType
{
    Other = 0,
    Integrated = 1,
    Discrete = 2,
    Virtual = 3,
    Cpu = 4
}
