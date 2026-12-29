namespace Adamantium.Graphics.Core;

/// <summary>How a device operation ended; values match VkResult.</summary>
public enum GraphicsResult
{
    Success = 0,
    NotReady = 1,
    Timeout = 2,
    Incomplete = 5,
    OutOfHostMemory = -1,
    OutOfDeviceMemory = -2,
    InitializationFailed = -3,
    DeviceLost = -4,
    Unknown = -13,
    SurfaceLost = -1000000000,
    Suboptimal = 1000001003,
    OutOfDate = -1000001004
}
