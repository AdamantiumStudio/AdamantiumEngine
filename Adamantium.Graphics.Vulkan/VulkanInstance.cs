using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.Core.Collections;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Vulkan.Core;
using Adamantium.Vulkan.Core.Interop;
using Adamantium.Vulkan.Linux;
using Adamantium.Vulkan.Loader;
using Adamantium.Vulkan.Metal;
using Adamantium.Vulkan.Windows;
using Serilog;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The application's Vulkan instance: its layers and extensions, the graphics cards it finds and the windows'
/// surfaces.</summary>
public unsafe class VulkanInstance : DisposableBase
{
    private const string EngineName = "AdamantiumEngine";
        
    private delegate* unmanaged<DebugUtilsMessageSeverityFlagBitsEXT, DebugUtilsMessageTypeFlagBitsEXT, VkDebugUtilsMessengerCallbackDataEXT*, void*, VkBool32> debugCallback;
    private DebugUtilsMessengerEXT debugMessenger;
        
    internal Instance VkInstance { get; private set; }

    public string ApplicationName { get; set; }

    public bool IsInDebugMode { get; set; }

    /// <summary>What the instance was asked for: its extensions and layers.</summary>
    public VulkanSettings Settings { get; }

    /// <summary>Instance layers this instance actually enabled.</summary>
    public IReadOnlySet<string> EnabledLayers { get; private set; } = new HashSet<string>();

    /// <summary>Instance extensions this instance actually enabled.</summary>
    public IReadOnlySet<string> EnabledInstanceExtensions { get; private set; } = new HashSet<string>();

    public bool IsExtensionEnabled(string extension) => EnabledInstanceExtensions.Contains(extension);

    private readonly Dictionary<IntPtr, SurfaceKHR> availableSurfaces;

    private readonly Dictionary<IntPtr, int> surfaceHolders = new();
    private readonly object _surfaceHoldersLock = new();

    static VulkanInstance()
    {
        VulkanDllMap.Register();
    }

    internal AdamantiumCollection<VulkanGraphicsAdapter> GraphicsAdapters { get; private set; }

    internal VulkanGraphicsAdapter MainGraphicsAdapter { get; set; }

    private VulkanGraphicsAdapter FindBestSuitableAdapter()
    {
        var discreteAdapter = GraphicsAdapters.FirstOrDefault(x => x.Type == GraphicsAdapterType.Discrete);
        if (discreteAdapter == null)
        {
            discreteAdapter =
                GraphicsAdapters.FirstOrDefault(x => x.Type == GraphicsAdapterType.Integrated) ??
                GraphicsAdapters[0];
        }

        // Hybrid-graphics laptops expose both an integrated (Intel, tiny device-local heap shared with system RAM)
        // and a discrete GPU; pick the discrete one. Log the choice so an unexpected fallback to integrated (which
        // OOMs on modest allocations) is visible at a glance.
        foreach (var adapter in GraphicsAdapters)
        {
            Log.Logger.Debug("[GPU] available: {Device} ({Type})", adapter.Name, adapter.Type);
        }
        Log.Logger.Debug("[GPU] selected: {Device} ({Type})", discreteAdapter.Name, discreteAdapter.Type);

        // Dump memory heaps/types so we can see the host-visible-DEVICE_LOCAL window size: ~256 MB heap => no
        // Resizable BAR (the BAR window is the bottleneck); a heap ~= total VRAM with a DEVICE_LOCAL|HOST_VISIBLE
        // type pointing at it => ReBAR is on (CPU can write the whole VRAM directly, no staging needed).
        discreteAdapter.Adapter.GetPhysicalDeviceMemoryProperties(out var memProps);
        for (uint h = 0; h < memProps.MemoryHeapCount; h++)
        {
            var heap = memProps.MemoryHeaps.Span[(int)h];
            Log.Logger.Debug("[MEM] heap {Heap}: {Megabytes} MB flags={Flags}", h, (ulong)heap.Size / (1024 * 1024),
                (MemoryHeapFlagBits)heap.Flags);
        }
        for (uint t = 0; t < memProps.MemoryTypeCount; t++)
        {
            var mt = memProps.MemoryTypes.Span[(int)t];
            Log.Logger.Debug("[MEM] type {Type}: heap {Heap} {Flags}", t, mt.HeapIndex, (MemoryPropertyFlags)mt.PropertyFlags);
        }

        return discreteAdapter;
    }

    private VulkanInstance(string appName, bool enableDebug, VulkanSettings settings)
    {
        availableSurfaces = new Dictionary<IntPtr, SurfaceKHR>();
        debugCallback = &DebugCallback;
        ApplicationName = appName;
        IsInDebugMode = enableDebug;
        Settings = settings;
        CreateInstance(appName);
        GraphicsAdapters = new AdamantiumCollection<VulkanGraphicsAdapter>();
        EnumerateGraphicAdapters();
        MainGraphicsAdapter = FindBestSuitableAdapter();
    }
        
    private void CreateInstance(string appName)
    {
        var appInfo = new ApplicationInfo();
        appInfo.PApplicationName = appName;
        appInfo.ApplicationVersion = Constants.VK_MAKE_API_VERSION(1, 0, 0, 0);
        appInfo.PEngineName = EngineName;
        appInfo.EngineVersion = Constants.VK_MAKE_API_VERSION(1, 0, 0, 0);
        appInfo.ApiVersion = Constants.VK_MAKE_API_VERSION(1, 4, 309, 0);

        var createInfo = new InstanceCreateInfo();
        createInfo.PApplicationInfo = appInfo;

        AddLayerFolders(Settings.LayerFolders);
        var layersAvailable = Instance.EnumerateInstanceLayerProperties();
        var available = Instance.EnumerateInstanceExtensionProperties().Select(x => x.ExtensionName).ToHashSet();

        var availableLayers = new HashSet<string>(layersAvailable.Select(x => x.LayerName));
        var asked = IsInDebugMode ? Settings.DebugLayers.Concat(Settings.Layers) : Settings.Layers;
        var enabledLayers = asked.Distinct().Where(availableLayers.Contains).ToArray();

        if (VulkanSettings.IsApple)
        {
            var driver = KosmicKrispDriver.Load();
            available = GetDirectDriverExtensions(available, driver, enabledLayers);
            createInfo.PNext = driver.CreateLoadingList();
        }

        var missing = Settings.InstanceExtensions.Where(x => !available.Contains(x)).ToArray();
        if (missing.Length > 0)
        {
            throw new ExtensionNotSupportedException("Vulkan loader", missing);
        }

        var enabled = Settings.InstanceExtensions.Concat(Settings.OptionalInstanceExtensions.Where(available.Contains))
            .Distinct().ToArray();
        EnabledInstanceExtensions = new HashSet<string>(enabled, StringComparer.Ordinal);
        createInfo.PEnabledExtensionNames = enabled;
        createInfo.EnabledExtensionCount = (uint)enabled.Length;

        EnabledLayers = new HashSet<string>(enabledLayers, StringComparer.Ordinal);
        createInfo.EnabledLayerCount = (uint)enabledLayers.Length;
        createInfo.PEnabledLayerNames = enabledLayers;
        if (IsInDebugMode && !Settings.DebugLayers.Any(availableLayers.Contains))
        {
            Console.Error.WriteLine("[vk] graphics debug requested but no validation layers are installed (Vulkan SDK?) - running without them");
        }

        VkInstance = Instance.Create(createInfo);
        NativePointer = new IntPtr(VkInstance.NativePointer);

        if (IsInDebugMode && IsExtensionEnabled(Constants.VK_EXT_DEBUG_UTILS_EXTENSION_NAME))
        {
            EnableDebug();
        }
    }

    private static HashSet<string> GetDirectDriverExtensions(HashSet<string> listed, KosmicKrispDriver driver,
        IEnumerable<string> layers)
    {
        var offered = new HashSet<string>(driver.InstanceExtensions, StringComparer.Ordinal)
        {
            Constants.VK_LUNARG_DIRECT_DRIVER_LOADING_EXTENSION_NAME
        };

        foreach (var layer in layers)
            offered.UnionWith(Instance.EnumerateInstanceExtensionProperties(layer).Select(x => x.ExtensionName));

        listed.IntersectWith(offered);
        return listed;
    }

    private void EnableDebug()
    {
        DebugUtilsMessengerCreateInfoEXT debugInfo = new DebugUtilsMessengerCreateInfoEXT();
        debugInfo.MessageSeverity = (DebugUtilsMessageSeverityFlagBitsEXT.InfoBitExt |
                                     DebugUtilsMessageSeverityFlagBitsEXT.WarningBitExt |
                                     DebugUtilsMessageSeverityFlagBitsEXT.ErrorBitExt);
        debugInfo.MessageType = (DebugUtilsMessageTypeFlagBitsEXT.GeneralBitExt |
                                 DebugUtilsMessageTypeFlagBitsEXT.ValidationBitExt |
                                 DebugUtilsMessageTypeFlagBitsEXT.PerformanceBitExt);
        debugInfo.PfnUserCallback = debugCallback;
        CreateDebugUtilsMessenger(debugInfo, out debugMessenger);
    }

    public IntPtr NativePointer { get; private set; }

    internal void EnumerateGraphicAdapters()
    {
        var devices = VkInstance.EnumeratePhysicalDevices();
        GraphicsAdapters.Clear();
        foreach (var physicalDevice in devices)
        {
            GraphicsAdapters.Add(new VulkanGraphicsAdapter(physicalDevice));
        }
    }

    public static VulkanInstance Create(string appName, bool enableDebug, VulkanSettings settings)
    {
        return new VulkanInstance(appName, enableDebug, settings);
    }

    private static void AddLayerFolders(IEnumerable<string> folders)
    {
        const string variable = "VK_ADD_LAYER_PATH";
        var current = OperatingSystem.IsWindows()
            ? Environment.GetEnvironmentVariable(variable)
            : Marshal.PtrToStringUTF8(PosixInterop.GetEnvironment(variable));
        var paths = (current ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        var added = folders.Where(Directory.Exists).Where(folder => !paths.Contains(folder)).ToList();
        if (added.Count == 0)
        {
            return;
        }

        var value = string.Join(Path.PathSeparator, paths.Concat(added));
        if (OperatingSystem.IsWindows())
        {
            Environment.SetEnvironmentVariable(variable, value);
        }
        else
        {
            PosixInterop.SetEnvironment(variable, value, 1);
        }
    }

    /// <summary>The surface for the output's window, made the first time it is asked for. Each call holds it once more,
    /// and <see cref="ReleaseSurface"/> lets go of it.</summary>
    public SurfaceKHR GetOrCreateSurface(PresentationParameters parameters)
    {
        lock (_surfaceHoldersLock)
        {
            var surface = SurfaceFor(parameters);
            surfaceHolders[parameters.OutputHandle] = surfaceHolders.GetValueOrDefault(parameters.OutputHandle) + 1;
            return surface;
        }
    }

    /// <summary>Whether the device composes the surface of the output's window with its alpha.</summary>
    public bool SurfaceComposesWithAlpha(PresentationParameters parameters, PhysicalDevice device)
    {
        lock (_surfaceHoldersLock)
        {
            var surface = GetOrCreateSurface(parameters);
            try
            {
                return surface.ComposesWithAlpha(device);
            }
            finally
            {
                ReleaseSurface(parameters.OutputHandle);
            }
        }
    }

    /// <summary>
    /// Lets go of the surface held for this window, and destroys it when nothing holds it any more - its swapchain must
    /// be gone by then. A surface kept past its window is kept on a handle that may come back for another: a wl_surface is
    /// memory libwayland frees, and the next window's can be at the same address, which then got the old surface back,
    /// made for a window that no longer existed.
    /// </summary>
    public void ReleaseSurface(IntPtr outputHandle)
    {
        lock (_surfaceHoldersLock)
        {
            if (!surfaceHolders.TryGetValue(outputHandle, out var holders))
            {
                return;
            }

            if (holders > 1)
            {
                surfaceHolders[outputHandle] = holders - 1;
                return;
            }

            surfaceHolders.Remove(outputHandle);
            if (availableSurfaces.Remove(outputHandle, out var surface))
            {
                VkInstance.DestroySurfaceKHR(surface);
            }
        }
    }

    private SurfaceKHR SurfaceFor(PresentationParameters parameters)
    {
        if (availableSurfaces.TryGetValue(parameters.OutputHandle, out var createSurface))
        {
            return createSurface;
        }

        // Headless: a window-less surface (VK_EXT_headless_surface) with a normal swapchain on top, so the
        // rest of the presentation path is unchanged. The extension isn't present everywhere - guard it so a
        // missing one is a clean managed error instead of a native null-function-pointer crash.
        if (parameters.PresenterType == PresenterType.Headless)
        {
            if (!IsExtensionEnabled(Constants.VK_EXT_HEADLESS_SURFACE_EXTENSION_NAME))
            {
                throw new NotSupportedException(
                    $"{Constants.VK_EXT_HEADLESS_SURFACE_EXTENSION_NAME} is not available on this Vulkan loader. " +
                    "IGraphicsDevice.CreatePresenter gives a render target for PresenterType.Headless there.");
            }

            var headlessSurface = VkInstance.CreateHeadlessSurface(new HeadlessSurfaceCreateInfoEXT());
            availableSurfaces.Add(parameters.OutputHandle, headlessSurface);
            return headlessSurface;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var surfaceInfo = new Win32SurfaceCreateInfoKHR();
            surfaceInfo.Hwnd = parameters.OutputHandle;
            surfaceInfo.Hinstance = parameters.HInstanceHandle;
            var surface = VkInstance.CreateWin32Surface(surfaceInfo);

            availableSurfaces.Add(parameters.OutputHandle, surface);

            return surface;
        }
            
        if (VulkanSettings.IsApple)
        {
            var surfaceInfo = new MetalSurfaceCreateInfoEXT();
            surfaceInfo.PLayer = parameters.OutputHandle;
            var surface = VkInstance.CreateMetalSurface(surfaceInfo);

            availableSurfaces.Add(parameters.OutputHandle, surface);

            return surface;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            if (!IsExtensionEnabled(Constants.VK_KHR_WAYLAND_SURFACE_EXTENSION_NAME))
            {
                throw new NotSupportedException(
                    $"{Constants.VK_KHR_WAYLAND_SURFACE_EXTENSION_NAME} is not available on this Vulkan loader, so no " +
                    "window can be presented to. Use PresenterType.Headless or RenderTarget for off-screen rendering.");
            }

            if (parameters.DisplayHandle == IntPtr.Zero)
            {
                throw new ArgumentException(
                    "A Wayland surface needs the wl_display as DisplayHandle, besides the wl_surface as OutputHandle.",
                    nameof(parameters));
            }

            var surfaceInfo = new WaylandSurfaceCreateInfoKHR();
            surfaceInfo.Display = parameters.DisplayHandle;
            surfaceInfo.Surface = parameters.OutputHandle;
            var surface = VkInstance.CreateWaylandSurface(surfaceInfo);

            availableSurfaces.Add(parameters.OutputHandle, surface);

            return surface;
        }

        throw new NotSupportedException("Current platform is not supported yet for Surface creation");
    }
        
    private Result CreateDebugUtilsMessenger(DebugUtilsMessengerCreateInfoEXT pCreateInfo, out DebugUtilsMessengerEXT pDebugMessenger)
    {
        pDebugMessenger = null;
        var result = VkInstance.CreateDebugUtilsMessengerEXT(pCreateInfo, null, out pDebugMessenger);
        // var ptr = VkInstance.GetInstanceProcAddr("vkCreateDebugUtilsMessengerEXT");
        // var func = new PFN_vkCreateDebugUtilsMessengerEXT(ptr);
        // var infoPtr = NativeUtils.StructOrEnumToPointer(pCreateInfo.ToNative());
        // var result = func.Invoke(VkInstance, infoPtr, null, out var pDebugMessenger_t);
        // NativeUtils.Free(infoPtr);
        // pDebugMessenger = new DebugUtilsMessengerEXT(pDebugMessenger_t);
        return result;
    }

    private void DestroyDebugUtilsMessenger(DebugUtilsMessengerEXT debugMessenger)
    {
        var ptr = VkInstance.GetInstanceProcAddr("vkDestroyDebugUtilsMessengerEXT");
        var func = new PFN_vkDestroyDebugUtilsMessengerEXT(ptr);
        func.Invoke(VkInstance, debugMessenger, null);
    }

    // The most recent validation/error/warning messages from the layers, kept so a later failure (e.g. a
    // device-lost surfacing only as ErrorDeviceLost at the next WaitForFences) can report the REAL Vulkan cause
    // instead of a guess. Bounded ring buffer; thread-safe (the callback fires on arbitrary threads).
    private static readonly System.Collections.Concurrent.ConcurrentQueue<string> _recentValidation = new();

    /// <summary>A snapshot of the recent validation-layer error/warning messages (empty when validation is off).</summary>
    public static IReadOnlyList<string> RecentValidationMessages => _recentValidation.ToArray();

    [UnmanagedCallersOnly]
    private static VkBool32 DebugCallback(DebugUtilsMessageSeverityFlagBitsEXT messageSeverity, DebugUtilsMessageTypeFlagBitsEXT messageTypes, VkDebugUtilsMessengerCallbackDataEXT* pCallbackData, void* pUserData)
    {
        try
        {
            var message = new string((*pCallbackData).pMessage);
            Log.Logger.Debug(message);

            // Errors/warnings are the actionable ones: echo them to the console (the designer host redirects it into
            // its per-PID log) and remember them so a follow-up device error can quote the real validation message.
            var isError = (messageSeverity & DebugUtilsMessageSeverityFlagBitsEXT.ErrorBitExt) != 0;
            var isWarning = (messageSeverity & DebugUtilsMessageSeverityFlagBitsEXT.WarningBitExt) != 0;
            if (isError || isWarning)
            {
                Console.Error.WriteLine($"[vk-{(isError ? "error" : "warn")}] {message}");
                _recentValidation.Enqueue(message);
                while (_recentValidation.Count > 30) _recentValidation.TryDequeue(out _);
            }
        }
        catch { /* a diagnostic callback must never throw back into the driver */ }
        return 0;
    }

    public static implicit operator Instance(VulkanInstance vkInstance)
    {
        return vkInstance.VkInstance;
    }

    protected override void Dispose(bool disposeManaged)
    {
        // Never from the finalizer, which gets one whose constructor threw too: nothing it holds is sure to be there.
        if (!disposeManaged)
        {
            return;
        }

        foreach (var surface in availableSurfaces)
        {
            VkInstance?.DestroySurfaceKHR(surface.Value);
        }

        if (debugMessenger != null)
        {
            DestroyDebugUtilsMessenger(debugMessenger);
        }

        VkInstance?.Dispose();
        VkInstance = null;
        GraphicsAdapters.Clear();
    }
}