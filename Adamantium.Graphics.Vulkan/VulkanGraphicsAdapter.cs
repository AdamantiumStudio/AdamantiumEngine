using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>A graphics card as Vulkan gives it: its physical device, and what only Vulkan has.</summary>
internal sealed class VulkanGraphicsAdapter : GraphicsAdapter
{
    private const uint AmdVendor = 0x1002;

    private readonly object _dmaBufImportsLock = new();
    private readonly Dictionary<DmaBufImportQuery, DmaBufImport> _dmaBufImports = new();

    public VulkanGraphicsAdapter(PhysicalDevice device)
    {
        Adapter = device;
        UpdateData();
    }

    public PhysicalDevice Adapter { get; }

    public PhysicalDeviceProperties AdapterProperties { get; private set; }

    public bool IsAmd => AdapterProperties.VendorID == AmdVendor;

    public PhysicalDeviceDescriptorHeapPropertiesEXT DeviceHeapProperties { get; private set; }

    public uint MaxPushDescriptors { get; private set; }

    public PhysicalDeviceVulkan12Properties Vulkan12Properties { get; private set; }

    public PhysicalDeviceMeshShaderPropertiesEXT MeshShaderProperties { get; private set; }

    public ulong HostPointerAlignment { get; private set; }

    public bool SupportsHostImageCopy { get; private set; }

    public bool SupportsSwapchainMaintenance1 { get; private set; }

    public bool SupportsMaintenance7 { get; private set; }

    /// <summary>Whether a shader may compute with 16-bit numbers, whole and floating-point.</summary>
    public bool Supports16BitNumbers { get; private set; }

    /// <summary>The families of queues the device has.</summary>
    public QueueFamilyContainer FindQueueFamilies()
    {
        var container = new QueueFamilyContainer(Adapter);

        var queueFamilies = Adapter.GetQueueFamilyProperties();

        for (uint index = 0; index < queueFamilies.Length; index++)
        {
            var info = new QueueFamilyInfo();
            var queueFamily = queueFamilies[index];
            info.Type = queueFamily.QueueFlags;
            info.FamilyIndex = index;
            info.Count = queueFamily.QueueCount;

            container.AddQueueFamily(info);
        }

        return container;
    }

    /// <summary>The first memory type of <paramref name="memoryTypeBits"/> with all the flags; false if none.</summary>
    public bool TryFindMemoryIndex(uint memoryTypeBits, MemoryPropertyFlags propertyFlags, out uint index)
    {
        var memProperties = Adapter.GetPhysicalDeviceMemoryProperties();
        for (index = 0; index < memProperties.MemoryTypeCount; index++)
        {
            if (((memoryTypeBits >> (int)index) & 1) == 1 &&
                ((MemoryPropertyFlags)memProperties.MemoryTypes.Span[(int)index].PropertyFlags).HasFlag(propertyFlags))
            {
                return true;
            }
        }

        index = 0;
        return false;
    }

    /// <summary>Whether the device exports, imports or both its timeline semaphores as handles of this type.</summary>
    public ExternalSemaphoreFeatureFlagBits GetTimelineSemaphoreFeatures(ExternalSemaphoreHandleTypeFlagBits handleType)
    {
        Adapter.GetPhysicalDeviceExternalSemaphoreProperties(new PhysicalDeviceExternalSemaphoreInfo
        {
            HandleType = handleType,
            PNext = new SemaphoreTypeCreateInfo { SemaphoreType = SemaphoreType.Timeline }
        }, out var properties);

        return (properties.CompatibleHandleTypes & handleType) == handleType ? properties.ExternalSemaphoreFeatures : 0;
    }

    /// <summary><see cref="GetTimelineSemaphoreFeatures"/> of binary semaphores, as a sync file is taken.</summary>
    public ExternalSemaphoreFeatureFlagBits GetBinarySemaphoreFeatures(ExternalSemaphoreHandleTypeFlagBits handleType)
    {
        Adapter.GetPhysicalDeviceExternalSemaphoreProperties(new PhysicalDeviceExternalSemaphoreInfo
        {
            HandleType = handleType
        }, out var properties);

        return (properties.CompatibleHandleTypes & handleType) == handleType ? properties.ExternalSemaphoreFeatures : 0;
    }

    /// <summary>Whether the device imports, exports or both a 2D optimal image through these handles.</summary>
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
        return Adapter.GetPhysicalDeviceImageFormatProperties2(info, ref properties) == Result.Success
            ? external.ExternalMemoryProperties.ExternalMemoryFeatures
            : 0;
    }

    /// <summary>Whether the device imports a 2D image of this DRM format modifier and planes from a DMA-BUF.</summary>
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

    public static implicit operator PhysicalDevice(VulkanGraphicsAdapter adapter) => adapter.Adapter;

    private void UpdateData()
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

        Adapter.GetPhysicalDeviceProperties2(ref properties2);
        MeshShaderProperties = meshProperties;

        AdapterProperties = properties2.Properties;
        Name = AdapterProperties.DeviceName;
        Type = (GraphicsAdapterType)AdapterProperties.DeviceType;
        MaxTextureDimension2D = AdapterProperties.Limits.MaxImageDimension2D;
        MaxTextureArrayLayers = AdapterProperties.Limits.MaxImageArrayLayers;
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

        Adapter.GetPhysicalDeviceFeatures2(ref features2);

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
        Supports16BitNumbers =
            layout12.ShaderFloat16 && features2.Features != null && (bool)features2.Features.ShaderInt16;
        SupportsDescriptorHeap = heapFeatures.DescriptorHeap && HasExtension(Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME);

        Serilog.Log.Logger.Debug("DescriptorHeap supported={Supported}", SupportsDescriptorHeap);
        Serilog.Log.Logger.Debug("HostImageCopy supported={Supported}", SupportsHostImageCopy);
        Serilog.Log.Logger.Debug("SwapchainMaintenance1 supported={Supported}", SupportsSwapchainMaintenance1);
        Serilog.Log.Logger.Debug("8-bit storage supported={Supported} (storageBuffer8BitAccess={StorageBuffer}, shaderInt8={ShaderInt8})",
            Supports8BitStorage, (bool)layout12.StorageBuffer8BitAccess, (bool)layout12.ShaderInt8);
    }

    private ulong LargestDeviceLocalHeapSize()
    {
        var memory = Adapter.GetPhysicalDeviceMemoryProperties();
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
        if (planeCount == 0 || Adapter.GetPhysicalDeviceImageFormatProperties2(info, ref properties) != Result.Success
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
        Adapter.GetPhysicalDeviceFormatProperties2(format, ref properties);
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
        Adapter.GetPhysicalDeviceFormatProperties2(format, ref properties);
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
        Adapter.EnumerateDeviceExtensionProperties(null, ref count, null);
        var extensions = new ExtensionProperties[count];
        Adapter.EnumerateDeviceExtensionProperties(null, ref count, extensions);
        return extensions.Any(extension => extension.ExtensionName == name);
    }
}
