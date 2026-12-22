using System;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>One range of device memory taken from an <see cref="IDeviceMemoryAllocator"/>; disposing it gives it back.</summary>
internal interface IMemoryAllocation : IDisposable
{
    DeviceMemory Memory { get; }

    ulong Offset { get; }

    ulong Size { get; }

    nuint MappedBase { get; }
}
