using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Core;

public unsafe class GraphicsAdapter
{
    private PhysicalDevice _physicalDevice;
    private VulkanInstance _vkInstance;
    private readonly object _dmaBufImportsLock = new();
    private readonly Dictionary<DmaBufImportQuery, DmaBufImport> _dmaBufImports = new();

    public GraphicsAdapter(PhysicalDevice device, VulkanInstance vkInstance)
    {
        _physicalDevice = device;
        _vkInstance = vkInstance;
        Adapter = device;
        device.GetPhysicalDeviceProperties(out var properties);
        AdapterProperties = properties;
        UpdateData();
    }

    public void UpdateData()
    {
        var vulkan11Properties = new PhysicalDeviceVulkan11Properties();
        var hostMemoryProperties = HasExtension(Constants.VK_EXT_EXTERNAL_MEMORY_HOST_EXTENSION_NAME)
            ? new PhysicalDeviceExternalMemoryHostPropertiesEXT { PNext = vulkan11Properties }
            : null;
        var drmProperties = HasExtension(Constants.VK_EXT_PHYSICAL_DEVICE_DRM_EXTENSION_NAME)
            ? new PhysicalDeviceDrmPropertiesEXT { PNext = (object)hostMemoryProperties ?? vulkan11Properties }
            : null;
        var vulkan12Properties = new PhysicalDeviceVulkan12Properties
        {
            PNext = (object)drmProperties ?? (object)hostMemoryProperties ?? vulkan11Properties
        };
        var vulkan14Properties = new PhysicalDeviceVulkan14Properties { PNext = vulkan12Properties };
        var heapProperties = new PhysicalDeviceDescriptorHeapPropertiesEXT { PNext = vulkan14Properties };
        var hasMeshShaderExtension = HasExtension(Constants.VK_EXT_MESH_SHADER_EXTENSION_NAME);
        var meshProperties = hasMeshShaderExtension
            ? new PhysicalDeviceMeshShaderPropertiesEXT { PNext = heapProperties }
            : null;
        var properties2 = new PhysicalDeviceProperties2
        {
            Properties = new PhysicalDeviceProperties(),
            PNext = (object)meshProperties ?? heapProperties
        };

        _physicalDevice.GetPhysicalDeviceProperties2(ref properties2);
        MeshShaderProperties = meshProperties;

        AdapterProperties = properties2.Properties;
        DeviceHeapProperties = heapProperties;
        MaxPushDescriptors = vulkan14Properties.MaxPushDescriptors;
        Vulkan12Properties = vulkan12Properties;
        MaxMemoryAllocationSize = vulkan11Properties.MaxMemoryAllocationSize;
        Luid = (bool)vulkan11Properties.DeviceLUIDValid && vulkan11Properties.DeviceLUID.Length == sizeof(long)
            ? BitConverter.ToInt64(vulkan11Properties.DeviceLUID.Span)
            : null;
        DeviceUuid = vulkan11Properties.DeviceUUID.Length == 16 ? new Guid(vulkan11Properties.DeviceUUID.Span) : Guid.Empty;
        RenderNode = drmProperties != null && (bool)drmProperties.HasRender
            ? $"/dev/dri/renderD{drmProperties.RenderMinor}"
            : null;
        HostPointerAlignment = hostMemoryProperties != null ? hostMemoryProperties.MinImportedHostPointerAlignment : 0UL;
        VideoMemorySize = LargestDeviceLocalHeapSize();

        var meshShader = new PhysicalDeviceMeshShaderFeaturesEXT();
        var maintenance7 = new PhysicalDeviceMaintenance7FeaturesKHR { PNext = meshShader };
        var maintenance = new PhysicalDeviceSwapchainMaintenance1FeaturesKHR { PNext = maintenance7 };
        var hostCopy = new PhysicalDeviceVulkan14Features { PNext = maintenance };
        var heapFeatures = new PhysicalDeviceDescriptorHeapFeaturesEXT { PNext = hostCopy };
        var layout12 = new PhysicalDeviceVulkan12Features();
        heapFeatures.PNext = layout12;
        layout12.PNext = hostCopy;
        var vulkan11 = new PhysicalDeviceVulkan11Features { PNext = heapFeatures };
        var features2 = new PhysicalDeviceFeatures2 { PNext = vulkan11 };

        _physicalDevice.GetPhysicalDeviceFeatures2(ref features2);

        SupportsImageCubeArray = features2.Features != null && (bool)features2.Features.ImageCubeArray;
        SupportsTessellationShaders = features2.Features != null && (bool)features2.Features.TessellationShader;
        SupportsDepthClamp = features2.Features != null && (bool)features2.Features.DepthClamp;
        SupportsDepthBiasClamp = features2.Features != null && (bool)features2.Features.DepthBiasClamp;
        SupportsFillModeNonSolid = features2.Features != null && (bool)features2.Features.FillModeNonSolid;
        SupportsMultiDrawIndirect = features2.Features != null && (bool)features2.Features.MultiDrawIndirect &&
                                    (bool)features2.Features.DrawIndirectFirstInstance;
        SupportsMeshShaders = hasMeshShaderExtension && meshShader.MeshShader;
        SupportsTaskShaders = SupportsMeshShaders && meshShader.TaskShader;
        SupportsHostImageCopy = hostCopy.HostImageCopy;
        SupportsYCbCrConversion = vulkan11.SamplerYcbcrConversion;
        SupportsSwapchainMaintenance1 = maintenance.SwapchainMaintenance1;
        SupportsMaintenance7 = maintenance7.Maintenance7;
        Supports8BitStorage = layout12.StorageBuffer8BitAccess && layout12.ShaderInt8;
        SupportsDescriptorHeap = heapFeatures.DescriptorHeap && HasExtension(Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME);

        Serilog.Log.Logger.Debug("DescriptorHeap supported={Supported}", SupportsDescriptorHeap);
        Serilog.Log.Logger.Debug("HostImageCopy supported={Supported}", SupportsHostImageCopy);
        Serilog.Log.Logger.Debug("SwapchainMaintenance1 supported={Supported}", SupportsSwapchainMaintenance1);
        Serilog.Log.Logger.Debug("8-bit storage supported={Supported} (storageBuffer8BitAccess={StorageBuffer}, shaderInt8={ShaderInt8})",
            Supports8BitStorage, (bool)layout12.StorageBuffer8BitAccess, (bool)layout12.ShaderInt8);
    }

    private ulong LargestDeviceLocalHeapSize()
    {
        var memory = _physicalDevice.GetPhysicalDeviceMemoryProperties();
        ulong largest = 0;
        for (var heap = 0; heap < memory.MemoryHeapCount; heap++)
        {
            var properties = memory.MemoryHeaps.Span[heap];
            if (((MemoryHeapFlagBits)properties.Flags).HasFlag(MemoryHeapFlagBits.DeviceLocalBit))
            {
                largest = Math.Max(largest, (ulong)properties.Size);
            }
        }

        return largest;
    }

    /// <summary>Whether the device exports its timeline semaphores as handles of this type, imports them from such
    /// handles, both or neither: what a shared surface hands its frames over with.</summary>
    public ExternalSemaphoreFeatureFlagBits GetTimelineSemaphoreFeatures(ExternalSemaphoreHandleTypeFlagBits handleType)
    {
        _physicalDevice.GetPhysicalDeviceExternalSemaphoreProperties(new PhysicalDeviceExternalSemaphoreInfo
        {
            HandleType = handleType,
            PNext = new SemaphoreTypeCreateInfo { SemaphoreType = SemaphoreType.Timeline }
        }, out var properties);

        return (properties.CompatibleHandleTypes & handleType) == handleType ? properties.ExternalSemaphoreFeatures : 0;
    }

    /// <summary>As <see cref="GetTimelineSemaphoreFeatures"/>, for binary semaphores - what a sync file is taken as.</summary>
    public ExternalSemaphoreFeatureFlagBits GetBinarySemaphoreFeatures(ExternalSemaphoreHandleTypeFlagBits handleType)
    {
        _physicalDevice.GetPhysicalDeviceExternalSemaphoreProperties(new PhysicalDeviceExternalSemaphoreInfo
        {
            HandleType = handleType
        }, out var properties);

        return (properties.CompatibleHandleTypes & handleType) == handleType ? properties.ExternalSemaphoreFeatures : 0;
    }

    /// <summary>Whether the device imports, exports or both a 2D optimal image of <paramref name="format"/> used as
    /// <paramref name="usage"/> through memory handles of <paramref name="handleType"/>; none where it takes no such
    /// image.</summary>
    public ExternalMemoryFeatureFlagBits GetExternalImageMemoryFeatures(Format format, ImageUsageFlagBits usage,
        ExternalMemoryHandleTypeFlagBits handleType)
    {
        var external = new ExternalImageFormatProperties();
        var properties = new ImageFormatProperties2 { PNext = external };
        var info = new PhysicalDeviceImageFormatInfo2
        {
            Format = format,
            Type = ImageType._2d,
            Tiling = ImageTiling.Optimal,
            Usage = usage,
            PNext = new PhysicalDeviceExternalImageFormatInfo { HandleType = handleType }
        };
        return _physicalDevice.GetPhysicalDeviceImageFormatProperties2(info, ref properties) == Result.Success
            ? external.ExternalMemoryProperties.ExternalMemoryFeatures
            : 0;
    }

    /// <summary>Whether the device imports a 2D image of <paramref name="format"/>, <paramref name="width"/> ×
    /// <paramref name="height"/>, laid out as DRM format modifier <paramref name="modifier"/> says in
    /// <paramref name="planeCount"/> planes - as many as the modifier has - used as <paramref name="usage"/>, from a
    /// DMA-BUF. Asked of the device once for each format, use and modifier.</summary>
    public bool ImportsDmaBuf(Format format, ImageUsageFlagBits usage, ulong modifier, int planeCount, uint width,
        uint height)
    {
        var query = new DmaBufImportQuery(format, usage, modifier);
        DmaBufImport import;
        lock (_dmaBufImportsLock)
        {
            if (!_dmaBufImports.TryGetValue(query, out import))
            {
                import = AskDmaBufImport(query);
                _dmaBufImports[query] = import;
            }
        }

        return import.Importable && import.PlaneCount == planeCount && width <= import.MaxWidth
               && height <= import.MaxHeight;
    }

    private DmaBufImport AskDmaBufImport(DmaBufImportQuery query)
    {
        var planeCount = GetDrmModifierPlaneCount(query.Format, query.Modifier);
        var external = new ExternalImageFormatProperties();
        var properties = new ImageFormatProperties2 { PNext = external };
        var info = new PhysicalDeviceImageFormatInfo2
        {
            Format = query.Format,
            Type = ImageType._2d,
            Tiling = ImageTiling.DrmFormatModifierExt,
            Usage = query.Usage,
            PNext = new PhysicalDeviceExternalImageFormatInfo
            {
                HandleType = ExternalMemoryHandleTypeFlagBits.DmaBufBitExt,
                PNext = new PhysicalDeviceImageDrmFormatModifierInfoEXT
                {
                    DrmFormatModifier = query.Modifier,
                    SharingMode = SharingMode.Exclusive
                }
            }
        };
        if (planeCount == 0 || _physicalDevice.GetPhysicalDeviceImageFormatProperties2(info, ref properties) != Result.Success
            || (external.ExternalMemoryProperties.ExternalMemoryFeatures & ExternalMemoryFeatureFlagBits.ImportableBit) == 0)
        {
            return default;
        }

        var extent = properties.ImageFormatProperties.MaxExtent;
        return new DmaBufImport(true, planeCount, extent.Width, extent.Height);
    }

    private int GetDrmModifierPlaneCount(Format format, ulong modifier)
    {
        var list = new DrmFormatModifierPropertiesListEXT();
        var properties = new FormatProperties2 { PNext = list };
        _physicalDevice.GetPhysicalDeviceFormatProperties2(format, ref properties);
        if (list.DrmFormatModifierCount == 0)
        {
            return 0;
        }

        var modifiers = new DrmFormatModifierPropertiesEXT[list.DrmFormatModifierCount];
        for (var i = 0; i < modifiers.Length; i++)
        {
            modifiers[i] = new DrmFormatModifierPropertiesEXT();
        }

        list.PDrmFormatModifierProperties = modifiers;
        _physicalDevice.GetPhysicalDeviceFormatProperties2(format, ref properties);
        foreach (var known in list.PDrmFormatModifierProperties.Span)
        {
            if (known.DrmFormatModifier == modifier)
            {
                return (int)known.DrmFormatModifierPlaneCount;
            }
        }

        return 0;
    }

    private bool HasExtension(string name)
    {
        uint count = 0;
        _physicalDevice.EnumerateDeviceExtensionProperties(null, ref count, null);
        var extensions = new ExtensionProperties[count];
        _physicalDevice.EnumerateDeviceExtensionProperties(null, ref count, extensions);
        return extensions.Any(extension => extension.ExtensionName == name);
    }

    public PhysicalDeviceProperties AdapterProperties { get; private set; }

    public PhysicalDeviceDescriptorHeapPropertiesEXT DeviceHeapProperties { get; private set; }

    /// <summary>How many descriptors one push may carry: the most a pass can have on descriptor sets.</summary>
    public uint MaxPushDescriptors { get; private set; }

    /// <summary>The device's Vulkan 1.2 properties: among them the limits of update-after-bind descriptor sets.</summary>
    public PhysicalDeviceVulkan12Properties Vulkan12Properties { get; private set; }

    /// <summary>The limits of mesh and task shaders - among them how many workgroups one draw of mesh tasks may launch -
    /// or null when the device has no VK_EXT_mesh_shader.</summary>
    public PhysicalDeviceMeshShaderPropertiesEXT MeshShaderProperties { get; private set; }

    /// <summary>The most bytes one memory allocation may hold.</summary>
    public ulong MaxMemoryAllocationSize { get; private set; }

    public ulong VideoMemorySize { get; private set; }

    /// <summary>The adapter's LUID on Windows, as other APIs pick an adapter by: the low part in the low 32 bits, the
    /// high part in the high ones. Null where the driver gives none.</summary>
    public long? Luid { get; private set; }

    /// <summary>The adapter's UUID, the same in every process and API that sees it: a surface shared between processes
    /// is taken on the adapter of the same UUID.</summary>
    public Guid DeviceUuid { get; private set; }

    /// <summary>The adapter's DRM render node on Linux, as other processes there pick a GPU by; null where the driver
    /// names none.</summary>
    public string RenderNode { get; private set; }

    /// <summary>What the start and size of memory of the process imported as the adapter's must be a multiple of
    /// (VK_EXT_external_memory_host); 0 where it imports none.</summary>
    public ulong HostPointerAlignment { get; private set; }

    public bool SupportsHostImageCopy { get; private set; }

    /// <summary>Whether the device turns Y'CbCr textures to RGB as it samples them: the samplerYcbcrConversion feature.
    /// </summary>
    public bool SupportsYCbCrConversion { get; private set; }

    /// <summary>Whether the device views an array of cubes as one - a DDS of several cubes needs it.</summary>
    public bool SupportsImageCubeArray { get; private set; }

    /// <summary>Whether the device runs hull and domain shaders: the tessellationShader feature.</summary>
    public bool SupportsTessellationShaders { get; private set; }

    /// <summary>Whether the device can clamp each fragment's depth to the depth range instead of clipping at the near
    /// and far planes: the depthClamp feature.</summary>
    public bool SupportsDepthClamp { get; private set; }

    /// <summary>Whether a depth bias may be capped: the depthBiasClamp feature.</summary>
    public bool SupportsDepthBiasClamp { get; private set; }

    /// <summary>Whether polygons may be drawn as lines or points: the fillModeNonSolid feature.</summary>
    public bool SupportsFillModeNonSolid { get; private set; }

    /// <summary>Whether one indirect draw may issue many draws, each naming its own first instance: the multiDrawIndirect
    /// and drawIndirectFirstInstance features together.</summary>
    public bool SupportsMultiDrawIndirect { get; private set; }

    /// <summary>Whether the device runs mesh shaders: VK_EXT_mesh_shader and its meshShader feature.</summary>
    public bool SupportsMeshShaders { get; private set; }

    /// <summary>Whether the device runs task shaders before mesh shaders: the taskShader feature of VK_EXT_mesh_shader.
    /// </summary>
    public bool SupportsTaskShaders { get; private set; }

    /// <summary>Whether a storage buffer may hold 8-bit members and a shader may compute with them - the pair the
    /// instance records need to carry color as four BYTES rather than as a packed word.</summary>
    public bool Supports8BitStorage { get; private set; }

    /// <summary>Whether the device supports the swapchainMaintenance1 FEATURE, not merely the extension.</summary>
    public bool SupportsSwapchainMaintenance1 { get; private set; }

    /// <summary>Whether the device supports the maintenance7 FEATURE, which lets a render pass mix inline draws with
    /// executed secondary command buffers.</summary>
    public bool SupportsMaintenance7 { get; private set; }

    /// <summary>Whether the device has the descriptor heap (VK_EXT_descriptor_heap), extension and feature: the one way
    /// to resources besides descriptor sets, see <see cref="DescriptorModel"/>.</summary>
    public bool SupportsDescriptorHeap { get; private set; }

    public PhysicalDeviceType DeviceType => AdapterProperties.DeviceType;
    
    public PhysicalDevice Adapter { get; }
    
    public static implicit operator PhysicalDevice(GraphicsAdapter adapter)
    {
        return adapter._physicalDevice;
    }
}