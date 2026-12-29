using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The graphics card behind a WebGPU device, as far as the browser tells of it.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuGraphicsAdapter : GraphicsAdapter
{
    private readonly HashSet<GpuFeatureName> _features = [];

    public WebGpuGraphicsAdapter(GpuDevice device)
    {
        var info = device.AdapterInfo;
        var named = string.Join(' ', new[] { info.Vendor, info.Architecture }.Where(part => part.Length > 0));
        Name = info.Description.Length > 0 ? info.Description : named.Length > 0 ? named : "WebGPU";
        Type = info.IsFallbackAdapter ? GraphicsAdapterType.Cpu : GraphicsAdapterType.Other;

        var limits = device.Limits;
        MaxTextureDimension2D = limits.MaxTextureDimension2D;
        MaxTextureArrayLayers = limits.MaxTextureArrayLayers;
        MaxMemoryAllocationSize = limits.MaxBufferSize;
        MaxDeviceMemory = ulong.Min(limits.MaxBufferSize, limits.MaxStorageBufferBindingSize);
        SupportsImageCubeArray = true;

        foreach (var feature in System.Enum.GetValues<GpuFeatureName>())
        {
            if (device.Features.Contains(feature))
            {
                _features.Add(feature);
            }
        }
    }

    public ulong MaxDeviceMemory { get; }

    public bool Has(GpuFeatureName feature) => _features.Contains(feature);
}
