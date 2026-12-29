using System;
using System.Buffers.Binary;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>The graphics card behind a Metal device.</summary>
internal sealed class MetalGraphicsAdapter : GraphicsAdapter
{
    /// <summary>The most a texture of three dimensions takes a side.</summary>
    public const uint LargestVolumeSide = 2048;

    // Of every family that has Metal 4, by Apple's table of feature sets.
    private const uint LargestSide = 16384;
    private const uint MostLayers = 2048;

    public MetalGraphicsAdapter(Device device)
    {
        Name = device.Name;
        Type = GraphicsAdapterType.Integrated;
        MaxTextureDimension2D = LargestSide;
        MaxTextureArrayLayers = MostLayers;
        MaxMemoryAllocationSize = device.MaxBufferLength;
        VideoMemorySize = device.RecommendedMaxWorkingSetSize;
        SupportsImageCubeArray = true;
        SupportsDepthClamp = true;
        SupportsDepthBiasClamp = true;
        SupportsFillModeNonSolid = true;
        SupportsMultiDrawIndirect = true;
        SupportsMeshShaders = true;
        SupportsTaskShaders = true;
        SupportsRayTracing = device.SupportsRaytracing && device.SupportsRaytracingFromRender;
        SupportsDenoising = TemporalDenoisedScalerDescriptor.SupportsMetal4FX(device);
        Supports8BitStorage = true;
        SupportsYCbCrConversion = true;
        DeviceUuid = CreateUuid(device.RegistryID);
    }

    /// <summary>The card's number in the system's registry as Vulkan on a Mac writes it into the UUID.</summary>
    private static Guid CreateUuid(ulong registryId)
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes.Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, registryId);
        return new Guid(bytes);
    }
}
