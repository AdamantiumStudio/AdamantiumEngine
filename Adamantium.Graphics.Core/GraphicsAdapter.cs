using System;

namespace Adamantium.Graphics.Core;

/// <summary>A graphics card: what it is, its limits and what it can do, as the back end found it.</summary>
public abstract class GraphicsAdapter
{
    public string Name { get; protected set; }

    public GraphicsAdapterType Type { get; protected set; }

    public uint MaxTextureDimension2D { get; protected set; }

    public uint MaxTextureArrayLayers { get; protected set; }

    /// <summary>The most bytes one memory allocation may hold.</summary>
    public ulong MaxMemoryAllocationSize { get; protected set; }

    public ulong VideoMemorySize { get; protected set; }

    /// <summary>The adapter's LUID on Windows, as other APIs pick an adapter by: the low part in the low 32 bits, the
    /// high part in the high ones. Null where the driver gives none.</summary>
    public long? Luid { get; protected set; }

    /// <summary>The adapter's UUID, the same in every process and API that sees it: a surface shared between processes
    /// is taken on the adapter of the same UUID.</summary>
    public Guid DeviceUuid { get; protected set; }

    /// <summary>The adapter's DRM render node on Linux, as other processes there pick a GPU by; null where the driver
    /// names none.</summary>
    public string RenderNode { get; protected set; }

    public bool SupportsYCbCrConversion { get; protected set; }

    /// <summary>Whether the device views an array of cubes as one - a DDS of several cubes needs it.</summary>
    public bool SupportsImageCubeArray { get; protected set; }

    public bool SupportsTessellationShaders { get; protected set; }

    public bool SupportsDepthClamp { get; protected set; }

    public bool SupportsDepthBiasClamp { get; protected set; }

    public bool SupportsFillModeNonSolid { get; protected set; }

    public bool SupportsMultiDrawIndirect { get; protected set; }

    public bool SupportsMeshShaders { get; protected set; }

    public bool SupportsTaskShaders { get; protected set; }

    /// <summary>Whether a pixel or compute shader may trace rays through a scene.</summary>
    public bool SupportsRayTracing { get; protected set; }

    /// <summary>Whether a <see cref="Denoiser"/> can be made.</summary>
    public bool SupportsDenoising { get; protected set; }

    /// <summary>Whether a storage buffer may hold 8-bit members and a shader may compute with them - the pair the
    /// instance records need to carry color as four BYTES rather than as a packed word.</summary>
    public bool Supports8BitStorage { get; protected set; }

    public bool SupportsDescriptorHeap { get; protected set; }
}
