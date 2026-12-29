using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What the engine asks of Vulkan; optional extensions and layers are enabled where they are found.</summary>
public sealed class VulkanSettings
{
    /// <summary>The layer that gives shader objects to a device without them; off by itself on one with them.</summary>
    public const string ShaderObjectLayer = "VK_LAYER_KHRONOS_shader_object";

    internal static bool IsApple => OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS();

    public List<string> InstanceExtensions { get; } = [];

    public List<string> OptionalInstanceExtensions { get; } = [];

    public List<string> Layers { get; } = [];

    public List<string> DebugLayers { get; } = [];

    public List<string> LayerFolders { get; } = [];

    public List<string> DeviceExtensions { get; } = [];

    public List<string> OptionalDeviceExtensions { get; } = [];

    /// <summary>What the engine needs on this platform, to add to or change.</summary>
    public static VulkanSettings CreateDefault()
    {
        var settings = new VulkanSettings();
        settings.InstanceExtensions.Add(Constants.VK_KHR_SURFACE_EXTENSION_NAME);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            settings.InstanceExtensions.Add(Constants.VK_KHR_WIN32_SURFACE_EXTENSION_NAME);
        }
        else if (IsApple)
        {
            settings.InstanceExtensions.Add(Constants.VK_EXT_METAL_SURFACE_EXTENSION_NAME);
            settings.InstanceExtensions.Add(Constants.VK_LUNARG_DIRECT_DRIVER_LOADING_EXTENSION_NAME);
        }

        settings.OptionalInstanceExtensions.AddRange(
        [
            Constants.VK_EXT_DEBUG_UTILS_EXTENSION_NAME,
            Constants.VK_EXT_HEADLESS_SURFACE_EXTENSION_NAME,
            Constants.VK_KHR_GET_SURFACE_CAPABILITIES_2_EXTENSION_NAME,
            Constants.VK_KHR_SURFACE_MAINTENANCE_1_EXTENSION_NAME,
            Constants.VK_EXT_SURFACE_MAINTENANCE_1_EXTENSION_NAME
        ]);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            settings.OptionalInstanceExtensions.Add(Constants.VK_KHR_WAYLAND_SURFACE_EXTENSION_NAME);
        }

        settings.Layers.Add(ShaderObjectLayer);
        settings.DebugLayers.Add("VK_LAYER_KHRONOS_validation");
        settings.LayerFolders.Add(Path.Combine(AppContext.BaseDirectory, "vulkan", "layers", PlatformFolder()));

        settings.DeviceExtensions.AddRange(
        [
            Constants.VK_KHR_SWAPCHAIN_EXTENSION_NAME,
            Constants.VK_EXT_SHADER_OBJECT_EXTENSION_NAME
        ]);

        settings.OptionalDeviceExtensions.AddRange(
        [
            Constants.VK_EXT_MEMORY_BUDGET_EXTENSION_NAME,
            Constants.VK_EXT_DESCRIPTOR_HEAP_EXTENSION_NAME,
            Constants.VK_KHR_EXTERNAL_MEMORY_WIN32_EXTENSION_NAME,
            Constants.VK_KHR_EXTERNAL_SEMAPHORE_WIN32_EXTENSION_NAME,
            Constants.VK_KHR_EXTERNAL_MEMORY_FD_EXTENSION_NAME,
            Constants.VK_KHR_EXTERNAL_SEMAPHORE_FD_EXTENSION_NAME,
            Constants.VK_EXT_EXTERNAL_MEMORY_DMA_BUF_EXTENSION_NAME,
            Constants.VK_EXT_IMAGE_DRM_FORMAT_MODIFIER_EXTENSION_NAME,
            Constants.VK_EXT_QUEUE_FAMILY_FOREIGN_EXTENSION_NAME,
            Constants.VK_EXT_EXTERNAL_MEMORY_HOST_EXTENSION_NAME,
            Constants.VK_EXT_DEVICE_FAULT_EXTENSION_NAME,
            Constants.VK_KHR_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME,
            Constants.VK_EXT_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME,
            Constants.VK_KHR_MAINTENANCE_7_EXTENSION_NAME
        ]);

        return settings;
    }

    private static string PlatformFolder()
    {
        var system = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "osx"
            : "linux";
        var architecture = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        return $"{system}-{architecture}";
    }
}
